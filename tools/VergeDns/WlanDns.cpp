// Windows x64. Only the filters need elevation; no subscription or config is read.
#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
#include <windows.h>
#include <iphlpapi.h>
#include <shlobj.h>
#include <initguid.h>
#include <fwpmu.h>
#include <string>
#include <vector>
#pragma comment(lib, "fwpuclnt.lib")
#pragma comment(lib, "iphlpapi.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "ws2_32.lib")

static UINT32 IPv4(const SOCKET_ADDRESS& a) {
    if (!a.lpSockaddr || a.lpSockaddr->sa_family != AF_INET) return 0;
    return ntohl(reinterpret_cast<sockaddr_in*>(a.lpSockaddr)->sin_addr.s_addr);
}

// Fail open on a disabled guard, a stopped tunnel, or an unknown adapter layout.
static UINT64 ActiveWlan(const std::wstring& disabled) {
    if (GetFileAttributesW(disabled.c_str()) != INVALID_FILE_ATTRIBUTES) return 0;
    DWORD e = GetLastError();
    if (e != ERROR_FILE_NOT_FOUND && e != ERROR_PATH_NOT_FOUND) return 0;
    ULONG size = 32768;
    std::vector<BYTE> bytes(size);
    for (int i=0; i<3; ++i) {
        auto first = reinterpret_cast<IP_ADAPTER_ADDRESSES*>(bytes.data());
        DWORD status = GetAdaptersAddresses(AF_INET, GAA_FLAG_SKIP_ANYCAST | GAA_FLAG_SKIP_MULTICAST,
                                            nullptr, first, &size);
        if (status == ERROR_BUFFER_OVERFLOW) { bytes.resize(size); continue; }
        if (status != NO_ERROR) break;
        bool tun = false;
        UINT64 wlan = 0;
        for (auto p=first; p; p=p->Next) {
            if (p->OperStatus != IfOperStatusUp || !p->FriendlyName) continue;
            if (p->IfType == IF_TYPE_IEEE80211 && !_wcsicmp(p->FriendlyName, L"WLAN"))
                wlan = p->Luid.Value;
            if (_wcsicmp(p->FriendlyName, L"Meta")) continue;
            bool address = false, dns = false;
            for (auto a=p->FirstUnicastAddress; a; a=a->Next)
                if (IPv4(a->Address)==0xc6120001 && a->OnLinkPrefixLength==30) address = true;
            for (auto d=p->FirstDnsServerAddress; d; d=d->Next)
                if (IPv4(d->Address)==0xc6120002) dns = true;
            tun = address && dns;
        }
        return tun ? wlan : 0;
    }
    return 0;
}

static DWORD Attach(HANDLE& engine, UINT64 luid) {
    FWPM_SESSION0 session{};
    session.flags = FWPM_SESSION_FLAG_DYNAMIC;
    session.displayData.name = const_cast<wchar_t*>(L"ClashSwitch WLAN DNS");
    DWORD err = FwpmEngineOpen0(nullptr, RPC_C_AUTHN_WINNT, nullptr, &session, &engine);
    if (err) return err;
    FWPM_FILTER_CONDITION0 c[3]{};
    c[0].fieldKey = FWPM_CONDITION_IP_LOCAL_INTERFACE;
    c[0].conditionValue.type = FWP_UINT64;
    c[0].conditionValue.uint64 = &luid;
    c[1].fieldKey = FWPM_CONDITION_IP_REMOTE_PORT;
    c[1].conditionValue.type = FWP_UINT16;
    c[1].conditionValue.uint16 = 53;
    c[2].fieldKey = FWPM_CONDITION_IP_PROTOCOL;
    c[2].conditionValue.type = FWP_UINT8;
    FWPM_FILTER0 filter{};
    filter.displayData.name = session.displayData.name;
    filter.layerKey = FWPM_LAYER_OUTBOUND_TRANSPORT_V4;
    filter.subLayerKey = FWPM_SUBLAYER_UNIVERSAL;
    filter.action.type = FWP_ACTION_BLOCK;
    filter.weight.type = FWP_EMPTY;
    filter.numFilterConditions = ARRAYSIZE(c);
    filter.filterCondition = c;
    for (auto protocol : {IPPROTO_TCP, IPPROTO_UDP}) {
        c[2].conditionValue.uint8 = static_cast<UINT8>(protocol);
        err = FwpmFilterAdd0(engine, &filter, nullptr, nullptr);
        if (err) { FwpmEngineClose0(engine); engine=nullptr; return err; }
    }
    return ERROR_SUCCESS;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR args, int) {
    PWSTR folder = nullptr;
    if (FAILED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &folder))) return 2;
    const auto disabled = std::wstring(folder) + L"\\ClashSwitch\\VergeDnsPreview\\disabled";
    CoTaskMemFree(folder);
    if (!wcscmp(args, L"--check")) return ActiveWlan(disabled) ? 0 : 3;
    if (wcscmp(args, L"--restrict-wlan")) return 64;
    HANDLE engine = nullptr;
    UINT64 current = 0;
    for (;;) {
        const UINT64 next = ActiveWlan(disabled);
        if (current != next) {
            if (engine) { FwpmEngineClose0(engine); engine=nullptr; }
            current = 0;
            if (next) {
                DWORD err = Attach(engine, next);
                if (err) return static_cast<int>(err);
                current = next;
            }
        }
        Sleep(1500);
    }
}
