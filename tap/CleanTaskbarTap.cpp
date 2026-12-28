#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <objbase.h>
#include <ocidl.h>
#include <oleauto.h>
#include <atomic>
#include <cstdint>
#include <cwchar>
#include <string>
#include <unordered_map>
#include <vector>

// {7D8E5A21-4C9B-4E12-9F3A-8B2C1D4E5F60}
static const GUID CLSID_CleanTaskbarTap = {
    0x7D8E5A21, 0x4C9B, 0x4E12, {0x9F, 0x3A, 0x8B, 0x2C, 0x1D, 0x4E, 0x5F, 0x60}
};

// xamlom.idl GUIDs
static const GUID IID_IVisualTreeServiceCallback_ = {
    0xAA7A8931, 0x80E4, 0x4FEC, {0x8F, 0x3B, 0x55, 0x3F, 0x87, 0xB4, 0x96, 0x6E}
};
static const GUID IID_IVisualTreeServiceCallback2_ = {
    0xBAD9EB88, 0xAE77, 0x4397, {0xB9, 0x48, 0x5F, 0xA2, 0xDB, 0x0A, 0x19, 0xEA}
};
static const GUID IID_IVisualTreeService_ = {
    0xA593B11A, 0xD17F, 0x48BB, {0x8F, 0x66, 0x83, 0x91, 0x07, 0x31, 0xC8, 0xA5}
};
static const GUID IID_IVisualTreeService2_ = {
    0x130F5136, 0xEC43, 0x4F61, {0x89, 0xC7, 0x98, 0x01, 0xA3, 0x6D, 0x2E, 0x95}
};

typedef unsigned long long InstanceHandle;

enum VisualMutationType { VMT_Add = 0, VMT_Remove = 1 };
enum BaseValueSource { BVS_Unknown = 0 };
enum VisualElementState { VES_ErrorResolved = 0, VES_ErrorResourceNotFound = 1, VES_ErrorInvalidResource = 2 };

struct SourceInfo {
    BSTR FileName;
    unsigned int LineNumber;
    unsigned int ColumnNumber;
    unsigned int CharPosition;
    BSTR Hash;
};

struct ParentChildRelation {
    InstanceHandle Parent;
    InstanceHandle Child;
    unsigned int ChildIndex;
};

struct VisualElement {
    InstanceHandle Handle;
    SourceInfo SrcInfo;
    BSTR Type;
    BSTR Name;
    unsigned int NumChildren;
};

struct PropertyChainSource {
    InstanceHandle Handle;
    BSTR TargetType;
    BSTR Name;
    BaseValueSource Source;
    SourceInfo SrcInfo;
};

struct PropertyChainValue {
    unsigned int Index;
    BSTR Type;
    BSTR DeclaringType;
    BSTR ValueType;
    BSTR ItemType;
    BSTR Value;
    BOOL Overridden;
    long long MetadataBits;
    BSTR PropertyName;
    unsigned int PropertyChainIndex;
};

struct EnumType;
struct CollectionElementValue;
struct IBitmapData;

struct IVisualTreeServiceCallback : public IUnknown {
    virtual HRESULT STDMETHODCALLTYPE OnVisualTreeChange(
        ParentChildRelation relation,
        VisualElement element,
        VisualMutationType mutationType) = 0;
};

struct IVisualTreeServiceCallback2 : public IVisualTreeServiceCallback {
    virtual HRESULT STDMETHODCALLTYPE OnElementStateChanged(
        InstanceHandle element,
        VisualElementState elementState,
        LPCWSTR context) = 0;
};

struct IVisualTreeService : public IUnknown {
    virtual HRESULT STDMETHODCALLTYPE AdviseVisualTreeChange(IVisualTreeServiceCallback* callback) = 0;
    virtual HRESULT STDMETHODCALLTYPE UnadviseVisualTreeChange(IVisualTreeServiceCallback* callback) = 0;
    virtual HRESULT STDMETHODCALLTYPE GetEnums(unsigned int* count, EnumType** enums) = 0;
    virtual HRESULT STDMETHODCALLTYPE CreateInstance(BSTR typeName, BSTR value, InstanceHandle* instanceHandle) = 0;
    virtual HRESULT STDMETHODCALLTYPE GetPropertyValuesChain(
        InstanceHandle instanceHandle,
        unsigned int* sourceCount,
        PropertyChainSource** propertySources,
        unsigned int* propertyCount,
        PropertyChainValue** propertyValues) = 0;
    virtual HRESULT STDMETHODCALLTYPE SetProperty(InstanceHandle instanceHandle, InstanceHandle value, unsigned int propertyIndex) = 0;
    virtual HRESULT STDMETHODCALLTYPE ClearProperty(InstanceHandle instanceHandle, unsigned int propertyIndex) = 0;
    virtual HRESULT STDMETHODCALLTYPE GetCollectionCount(InstanceHandle instanceHandle, unsigned int* collectionSize) = 0;
    virtual HRESULT STDMETHODCALLTYPE GetCollectionElements(InstanceHandle instanceHandle, unsigned int startIndex, unsigned int* elementCount, CollectionElementValue** elementValues) = 0;
    virtual HRESULT STDMETHODCALLTYPE AddChild(InstanceHandle parent, InstanceHandle child, unsigned int index) = 0;
    virtual HRESULT STDMETHODCALLTYPE RemoveChild(InstanceHandle parent, unsigned int index) = 0;
    virtual HRESULT STDMETHODCALLTYPE ClearChildren(InstanceHandle parent) = 0;
};

struct IVisualTreeService2 : public IVisualTreeService {
    virtual HRESULT STDMETHODCALLTYPE GetPropertyIndex(InstanceHandle object, LPCWSTR propertyName, unsigned int* propertyIndex) = 0;
    virtual HRESULT STDMETHODCALLTYPE GetProperty(InstanceHandle object, unsigned int propertyIndex, InstanceHandle* value) = 0;
    virtual HRESULT STDMETHODCALLTYPE ReplaceResource(InstanceHandle resourceDictionary, InstanceHandle key, InstanceHandle newValue) = 0;
    virtual HRESULT STDMETHODCALLTYPE RenderTargetBitmap(InstanceHandle handle, int options, unsigned int maxPixelWidth, unsigned int maxPixelHeight, IBitmapData** bitmapData) = 0;
};

struct TapSharedState {
    uint32_t Version;
    uint32_t HostPid;
    uint32_t Active;   // 1 = clear Win11 XAML taskbar bg/borders, 0 = restore Win11 default
    uint32_t Shutdown; // 1 = unadvise and restore
};

static std::atomic<long> g_refCount{0};
static CRITICAL_SECTION g_lock;

static void FreeBstrSafe(BSTR& b) {
    if (b) {
        SysFreeString(b);
        b = nullptr;
    }
}

static void FreePropertyChain(
    unsigned int srcCnt,
    PropertyChainSource* srcs,
    unsigned int propCnt,
    PropertyChainValue* props) {
    if (srcs) {
        for (unsigned int i = 0; i < srcCnt; ++i) {
            FreeBstrSafe(srcs[i].TargetType);
            FreeBstrSafe(srcs[i].Name);
            FreeBstrSafe(srcs[i].SrcInfo.FileName);
            FreeBstrSafe(srcs[i].SrcInfo.Hash);
        }
        CoTaskMemFree(srcs);
    }
    if (props) {
        for (unsigned int i = 0; i < propCnt; ++i) {
            FreeBstrSafe(props[i].Type);
            FreeBstrSafe(props[i].DeclaringType);
            FreeBstrSafe(props[i].ValueType);
            FreeBstrSafe(props[i].ItemType);
            FreeBstrSafe(props[i].Value);
            FreeBstrSafe(props[i].PropertyName);
        }
        CoTaskMemFree(props);
    }
}

class CleanTaskbarTap final : public IObjectWithSite, public IVisualTreeServiceCallback2 {
    struct NodeInfo {
        InstanceHandle Parent = 0;
        std::wstring Type;
        std::wstring Name;
    };

    struct TargetElement {
        InstanceHandle Handle = 0;
        unsigned int FillIndex = 0xFFFFFFFF;
        unsigned int StrokeIndex = 0xFFFFFFFF;
        unsigned int OpacityIndex = 0xFFFFFFFF;
    };

    std::atomic<long> m_refs{1};
    IUnknown* m_site = nullptr;
    IVisualTreeService* m_vts = nullptr;

    std::unordered_map<InstanceHandle, NodeInfo> m_nodes;
    std::vector<TargetElement> m_targets;
    InstanceHandle m_transparentBrush = 0;
    InstanceHandle m_zeroDouble = 0;

    HANDLE m_mapHandle = nullptr;
    TapSharedState* m_shared = nullptr;
    HANDLE m_eventHandle = nullptr;
    HANDLE m_stopThreadEvent = nullptr;
    HANDLE m_workerThread = nullptr;
    DWORD m_workerThreadId = 0;
    bool m_currentlyActive = true;
    std::atomic<bool> m_advised{false};

    HWND m_msgHwnd = nullptr;
    DWORD m_msgThreadId = 0;
    WNDPROC m_origWndProc = nullptr;

    static constexpr UINT WM_TAP_APPLY = WM_APP + 101;
    static constexpr UINT WM_TAP_SHUTDOWN = WM_APP + 102;

    void SafeUnadvise() {
        if (m_advised.exchange(false, std::memory_order_acq_rel) && m_vts) {
            m_vts->UnadviseVisualTreeChange(this);
        }
    }

    static LRESULT CALLBACK MsgWndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
        auto* self = reinterpret_cast<CleanTaskbarTap*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
        if (self) {
            if (msg == WM_TAP_APPLY) {
                self->ApplyAll(wParam != 0);
                self->Release();
                return 0;
            }
            if (msg == WM_TAP_SHUTDOWN) {
                self->ApplyAll(false);
                self->SafeUnadvise();
                HWND toDestroy = nullptr;
                EnterCriticalSection(&g_lock);
                toDestroy = self->m_msgHwnd;
                self->m_msgHwnd = nullptr;
                self->m_msgThreadId = 0;
                LeaveCriticalSection(&g_lock);
                if (toDestroy) {
                    DestroyWindow(toDestroy);
                }
                self->Release();
                return 0;
            }
            if (self->m_origWndProc) {
                return CallWindowProcW(self->m_origWndProc, hwnd, msg, wParam, lParam);
            }
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    void EnsureMessageWindowOnUiThread() {
        if (m_msgHwnd) return;
        HWND tray = FindWindowW(L"Shell_TrayWnd", nullptr);
        DWORD trayTid = tray ? GetWindowThreadProcessId(tray, nullptr) : 0;
        if (trayTid != 0 && GetCurrentThreadId() == trayTid) {
            HWND hwnd = CreateWindowExW(0, L"STATIC", L"CleanTaskbarTapMsg", 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, nullptr, nullptr);
            if (hwnd) {
                SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(this));
                m_origWndProc = reinterpret_cast<WNDPROC>(SetWindowLongPtrW(hwnd, GWLP_WNDPROC, reinterpret_cast<LONG_PTR>(MsgWndProc)));
                EnterCriticalSection(&g_lock);
                m_msgThreadId = trayTid;
                m_msgHwnd = hwnd;
                LeaveCriticalSection(&g_lock);
            }
        }
    }

    void DispatchApply(bool active) {
        EnterCriticalSection(&g_lock);
        HWND hwnd = m_msgHwnd;
        LeaveCriticalSection(&g_lock);
        if (hwnd) {
            AddRef();
            if (!PostMessageW(hwnd, WM_TAP_APPLY, active ? 1 : 0, 0)) {
                Release();
            }
        } else {
            ApplyAll(active);
        }
    }

    void DispatchShutdown() {
        EnterCriticalSection(&g_lock);
        HWND hwnd = m_msgHwnd;
        LeaveCriticalSection(&g_lock);
        if (hwnd) {
            AddRef();
            if (!PostMessageW(hwnd, WM_TAP_SHUTDOWN, 0, 0)) {
                Release();
                ApplyAll(false);
                SafeUnadvise();
            }
        } else {
            ApplyAll(false);
            SafeUnadvise();
        }
    }

    bool IsTaskbarBackgroundDescendant(InstanceHandle handle) const {
        InstanceHandle cur = handle;
        for (int depth = 0; depth < 8; ++depth) {
            auto it = m_nodes.find(cur);
            if (it == m_nodes.end()) break;
            if (it->second.Name == L"HoverFlyoutBackgroundControl") {
                return false;
            }
            if (it->second.Name == L"BackgroundControl" &&
                it->second.Type.find(L"TaskbarBackground") != std::wstring::npos) {
                return true;
            }
            if (it->second.Parent == 0) break;
            cur = it->second.Parent;
        }
        return false;
    }

    bool IsTaskbarFrameDescendant(InstanceHandle handle) const {
        InstanceHandle cur = handle;
        for (int depth = 0; depth < 8; ++depth) {
            auto it = m_nodes.find(cur);
            if (it == m_nodes.end()) break;
            if (it->second.Type == L"Taskbar.TaskbarFrame") {
                return true;
            }
            if (it->second.Parent == 0) break;
            cur = it->second.Parent;
        }
        return false;
    }

    void EnsureBrushes() {
        if (!m_vts) return;
        if (m_transparentBrush == 0) {
            BSTR t = SysAllocString(L"Windows.UI.Xaml.Media.SolidColorBrush");
            BSTR v = SysAllocString(L"#00000000");
            m_vts->CreateInstance(t, v, &m_transparentBrush);
            SysFreeString(t);
            SysFreeString(v);
        }
        if (m_zeroDouble == 0) {
            BSTR t = SysAllocString(L"Windows.Foundation.Double");
            BSTR v = SysAllocString(L"0");
            m_vts->CreateInstance(t, v, &m_zeroDouble);
            SysFreeString(t);
            SysFreeString(v);
        }
    }

    void ApplyToTarget(const TargetElement& target, bool active, InstanceHandle brush, InstanceHandle zeroDbl) {
        if (!m_vts) return;
        if (active) {
            if (target.FillIndex != 0xFFFFFFFF && brush != 0) {
                m_vts->SetProperty(target.Handle, brush, target.FillIndex);
            }
            if (target.StrokeIndex != 0xFFFFFFFF && brush != 0) {
                m_vts->SetProperty(target.Handle, brush, target.StrokeIndex);
            }
            if (target.OpacityIndex != 0xFFFFFFFF && zeroDbl != 0) {
                m_vts->SetProperty(target.Handle, zeroDbl, target.OpacityIndex);
            }
        } else {
            if (target.FillIndex != 0xFFFFFFFF) {
                m_vts->ClearProperty(target.Handle, target.FillIndex);
            }
            if (target.StrokeIndex != 0xFFFFFFFF) {
                m_vts->ClearProperty(target.Handle, target.StrokeIndex);
            }
            if (target.OpacityIndex != 0xFFFFFFFF) {
                m_vts->ClearProperty(target.Handle, target.OpacityIndex);
            }
        }
    }

    void ApplyAll(bool active) {
        std::vector<TargetElement> snapshot;
        EnterCriticalSection(&g_lock);
        m_currentlyActive = active;
        snapshot = m_targets;
        LeaveCriticalSection(&g_lock);

        if (active) {
            EnsureBrushes();
        }
        for (const auto& target : snapshot) {
            ApplyToTarget(target, active, m_transparentBrush, m_zeroDouble);
        }
    }

    void RemoveTarget(InstanceHandle handle) {
        m_nodes.erase(handle);
        for (size_t i = 0; i < m_targets.size(); ++i) {
            if (m_targets[i].Handle == handle) {
                m_targets.erase(m_targets.begin() + static_cast<ptrdiff_t>(i));
                break;
            }
        }
    }

    static DWORD WINAPI MonitorThreadProc(LPVOID param) {
        HRESULT hrCo = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        auto* self = static_cast<CleanTaskbarTap*>(param);
        self->MonitorLoop();
        self->Release();
        if (SUCCEEDED(hrCo)) {
            CoUninitialize();
        }
        return 0;
    }

    void MonitorLoop() {
        HANDLE hostProc = nullptr;
        if (m_shared && m_shared->HostPid != 0) {
            hostProc = OpenProcess(SYNCHRONIZE, FALSE, m_shared->HostPid);
        }

        std::vector<HANDLE> waits;
        if (m_stopThreadEvent) waits.push_back(m_stopThreadEvent);
        if (m_eventHandle) waits.push_back(m_eventHandle);
        if (hostProc) waits.push_back(hostProc);

        bool lastWantedActive = m_currentlyActive;
        bool shouldShutdown = false;
        while (!waits.empty()) {
            DWORD res = WaitForMultipleObjects(static_cast<DWORD>(waits.size()), waits.data(), FALSE, 1000);
            if (res == WAIT_OBJECT_0) {
                break;
            }
            if (hostProc && res == WAIT_OBJECT_0 + static_cast<DWORD>(waits.size() - 1)) {
                shouldShutdown = true;
                break;
            }

            if (m_shared) {
                if (m_shared->Shutdown) {
                    shouldShutdown = true;
                    break;
                }
                bool wantActive = (m_shared->Active != 0);
                if (wantActive != lastWantedActive) {
                    lastWantedActive = wantActive;
                    DispatchApply(wantActive);
                }
            }
        }

        if (shouldShutdown) {
            DispatchShutdown();
        }
        if (hostProc) {
            CloseHandle(hostProc);
        }
    }

    void InitIpc() {
        m_mapHandle = OpenFileMappingW(FILE_MAP_READ, FALSE, L"Local\\CleanTaskbar_TapControl");
        if (m_mapHandle) {
            m_shared = static_cast<TapSharedState*>(MapViewOfFile(m_mapHandle, FILE_MAP_READ, 0, 0, sizeof(TapSharedState)));
        }
        m_eventHandle = OpenEventW(SYNCHRONIZE, FALSE, L"Local\\CleanTaskbar_TapEvent");
        m_stopThreadEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);

        if (m_shared) {
            m_currentlyActive = (m_shared->Active != 0);
            AddRef();
            m_workerThread = CreateThread(nullptr, 0, MonitorThreadProc, this, 0, &m_workerThreadId);
            if (!m_workerThread) {
                m_workerThreadId = 0;
                Release();
            }
        } else {
            m_currentlyActive = true;
        }
    }

    void CleanupIpc() {
        if (m_stopThreadEvent) {
            SetEvent(m_stopThreadEvent);
        }
        if (m_workerThread) {
            if (GetCurrentThreadId() != m_workerThreadId) {
                WaitForSingleObject(m_workerThread, 1500);
            }
            CloseHandle(m_workerThread);
            m_workerThread = nullptr;
            m_workerThreadId = 0;
        }
        if (m_stopThreadEvent) {
            CloseHandle(m_stopThreadEvent);
            m_stopThreadEvent = nullptr;
        }
        if (m_eventHandle) {
            CloseHandle(m_eventHandle);
            m_eventHandle = nullptr;
        }
        if (m_shared) {
            UnmapViewOfFile(m_shared);
            m_shared = nullptr;
        }
        if (m_mapHandle) {
            CloseHandle(m_mapHandle);
            m_mapHandle = nullptr;
        }
    }

public:
    CleanTaskbarTap() {
        g_refCount.fetch_add(1, std::memory_order_relaxed);
    }

    ~CleanTaskbarTap() {
        CleanupIpc();
        m_advised.store(false, std::memory_order_release);
        if (m_vts) {
            m_vts->Release();
            m_vts = nullptr;
        }
        if (m_site) {
            m_site->Release();
            m_site = nullptr;
        }
        g_refCount.fetch_sub(1, std::memory_order_relaxed);
    }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IObjectWithSite)) {
            *ppv = static_cast<IObjectWithSite*>(this);
        } else if (IsEqualIID(riid, IID_IVisualTreeServiceCallback_) || IsEqualIID(riid, IID_IVisualTreeServiceCallback2_)) {
            *ppv = static_cast<IVisualTreeServiceCallback2*>(this);
        } else {
            return E_NOINTERFACE;
        }
        AddRef();
        return S_OK;
    }

    ULONG STDMETHODCALLTYPE AddRef() override {
        return static_cast<ULONG>(m_refs.fetch_add(1, std::memory_order_relaxed) + 1);
    }

    ULONG STDMETHODCALLTYPE Release() override {
        long res = m_refs.fetch_sub(1, std::memory_order_acq_rel) - 1;
        if (res == 0) {
            delete this;
        }
        return static_cast<ULONG>(res);
    }

    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* pUnkSite) override {
        CleanupIpc();
        SafeUnadvise();
        EnterCriticalSection(&g_lock);
        HWND msgHwnd = m_msgHwnd;
        DWORD msgTid = m_msgThreadId;
        m_msgHwnd = nullptr;
        m_msgThreadId = 0;
        LeaveCriticalSection(&g_lock);
        if (msgHwnd && GetCurrentThreadId() == msgTid) {
            DestroyWindow(msgHwnd);
        }
        if (m_vts) {
            m_vts->Release();
            m_vts = nullptr;
        }
        if (m_site) {
            m_site->Release();
            m_site = nullptr;
        }
        if (!pUnkSite) {
            return S_OK;
        }

        m_site = pUnkSite;
        m_site->AddRef();

        HRESULT hr = pUnkSite->QueryInterface(IID_IVisualTreeService_, reinterpret_cast<void**>(&m_vts));
        if (SUCCEEDED(hr) && m_vts) {
            InitIpc();
            if (SUCCEEDED(m_vts->AdviseVisualTreeChange(this))) {
                m_advised.store(true, std::memory_order_release);
            }
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE GetSite(REFIID riid, void** ppvSite) override {
        if (!ppvSite) return E_POINTER;
        *ppvSite = nullptr;
        if (!m_site) return E_FAIL;
        return m_site->QueryInterface(riid, ppvSite);
    }

    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(
        ParentChildRelation relation,
        VisualElement element,
        VisualMutationType mutationType) override {
        EnsureMessageWindowOnUiThread();
        bool isTarget = false;
        TargetElement addedTarget;

        EnterCriticalSection(&g_lock);
        if (mutationType == VMT_Add) {
            NodeInfo info;
            info.Parent = relation.Parent;
            info.Type = element.Type ? element.Type : L"";
            info.Name = element.Name ? element.Name : L"";
            m_nodes[element.Handle] = info;

            if ((info.Name == L"BackgroundFill" || info.Name == L"BackgroundStroke") &&
                IsTaskbarBackgroundDescendant(element.Handle)) {
                isTarget = true;
            } else if (info.Name == L"ScreenEdgeStroke" && IsTaskbarFrameDescendant(element.Handle)) {
                isTarget = true;
            }

            if (isTarget) {
                bool exists = false;
                for (const auto& t : m_targets) {
                    if (t.Handle == element.Handle) {
                        exists = true;
                        break;
                    }
                }
                if (!exists) {
                    addedTarget.Handle = element.Handle;
                } else {
                    isTarget = false;
                }
            }
        } else {
            RemoveTarget(element.Handle);
        }
        LeaveCriticalSection(&g_lock);

        if (isTarget && m_vts) {
            unsigned int srcCnt = 0, propCnt = 0;
            PropertyChainSource* srcs = nullptr;
            PropertyChainValue* props = nullptr;
            if (SUCCEEDED(m_vts->GetPropertyValuesChain(addedTarget.Handle, &srcCnt, &srcs, &propCnt, &props))) {
                for (unsigned int i = 0; i < propCnt; ++i) {
                    const wchar_t* pn = props[i].PropertyName ? props[i].PropertyName : L"";
                    if (wcscmp(pn, L"Fill") == 0) addedTarget.FillIndex = props[i].Index;
                    else if (wcscmp(pn, L"Stroke") == 0) addedTarget.StrokeIndex = props[i].Index;
                    else if (wcscmp(pn, L"Opacity") == 0) addedTarget.OpacityIndex = props[i].Index;
                }
                FreePropertyChain(srcCnt, srcs, propCnt, props);
            }

            bool shouldApply = false;
            EnterCriticalSection(&g_lock);
            m_targets.push_back(addedTarget);
            shouldApply = m_currentlyActive;
            LeaveCriticalSection(&g_lock);

            if (shouldApply) {
                EnsureBrushes();
                ApplyToTarget(addedTarget, true, m_transparentBrush, m_zeroDouble);
            }
        }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE OnElementStateChanged(
        InstanceHandle,
        VisualElementState,
        LPCWSTR) override {
        return S_OK;
    }
};

class TapClassFactory final : public IClassFactory {
    std::atomic<long> m_refs{1};

public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IClassFactory)) {
            *ppv = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }

    ULONG STDMETHODCALLTYPE AddRef() override {
        return static_cast<ULONG>(m_refs.fetch_add(1, std::memory_order_relaxed) + 1);
    }

    ULONG STDMETHODCALLTYPE Release() override {
        long res = m_refs.fetch_sub(1, std::memory_order_acq_rel) - 1;
        if (res == 0) {
            delete this;
        }
        return static_cast<ULONG>(res);
    }

    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override {
        if (pUnkOuter) return CLASS_E_NOAGGREGATION;
        auto* obj = new CleanTaskbarTap();
        HRESULT hr = obj->QueryInterface(riid, ppv);
        obj->Release();
        return hr;
    }

    HRESULT STDMETHODCALLTYPE LockServer(BOOL fLock) override {
        if (fLock) g_refCount.fetch_add(1, std::memory_order_relaxed);
        else g_refCount.fetch_sub(1, std::memory_order_relaxed);
        return S_OK;
    }
};

extern "C" BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID) {
    if (fdwReason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(hinstDLL);
        InitializeCriticalSection(&g_lock);
    } else if (fdwReason == DLL_PROCESS_DETACH) {
        DeleteCriticalSection(&g_lock);
    }
    return TRUE;
}

extern "C" HRESULT __stdcall DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (!IsEqualCLSID(rclsid, CLSID_CleanTaskbarTap)) {
        return CLASS_E_CLASSNOTAVAILABLE;
    }
    auto* factory = new TapClassFactory();
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

extern "C" HRESULT __stdcall DllCanUnloadNow() {
    return g_refCount.load(std::memory_order_acquire) == 0 ? S_OK : S_FALSE;
}
