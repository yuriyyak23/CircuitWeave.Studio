// Opt-in Windows process-boundary test fixture. No external files or network are accessed.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <cstdlib>
#include <cwchar>
#include <iterator>
#include <string>
#include <vector>

static bool HasEnvironmentVariable(const wchar_t* name)
{
    return GetEnvironmentVariableW(name, nullptr, 0) != 0;
}

static bool EnvironmentEquals(const wchar_t* name, const std::wstring& expected)
{
    wchar_t value[32768]{};
    const DWORD length = GetEnvironmentVariableW(name, value, static_cast<DWORD>(std::size(value)));
    return length != 0 && length < std::size(value) &&
        _wcsicmp(value, expected.c_str()) == 0;
}

static bool EnvironmentIsWithinStage(const wchar_t* name, const std::wstring& stage)
{
    wchar_t value[32768]{};
    const DWORD length = GetEnvironmentVariableW(name, value, static_cast<DWORD>(std::size(value)));
    if (!length || length >= std::size(value)) return false;
    if (_wcsicmp(value, stage.c_str()) == 0) return true;
    return _wcsnicmp(value, stage.c_str(), stage.size()) == 0 &&
        (value[stage.size()] == L'\\' || value[stage.size()] == L'/');
}

int wmain(int argc, wchar_t** argv)
{
    if (argc == 3 && std::wcscmp(argv[1], L"--read-file") == 0)
    {
        HANDLE file = CreateFileW(argv[2], GENERIC_READ, FILE_SHARE_READ, nullptr,
            OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE) return 60;
        char buffer[4096]{};
        DWORD read = 0;
        const BOOL ok = ReadFile(file, buffer, sizeof(buffer), &read, nullptr);
        CloseHandle(file);
        if (!ok) return 61;
        DWORD written = 0;
        return WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), buffer, read, &written, nullptr) && written == read ? 0 : 62;
    }
    if (argc == 2 && std::wcscmp(argv[1], L"--appcontainer-ping") == 0) return 42;
    if (argc == 2 && std::wcscmp(argv[1], L"--environment-query") == 0)
    {
        wchar_t current[32768]{};
        const DWORD length = GetCurrentDirectoryW(static_cast<DWORD>(std::size(current)), current);
        if (!length || length >= std::size(current)) return 27;
        const std::wstring stage(current, length);
        std::printf("host_marker=%d launch_marker=%d path=%d userprofile_stage=%d localappdata_present=%d "
                    "localappdata_stage=%d localappdata_within_stage=%d appdata_stage=%d temp_present=%d "
                    "temp_stage=%d temp_within_stage=%d tmp_present=%d tmp_stage=%d tmp_within_stage=%d "
                    "systemroot=%d\n",
            HasEnvironmentVariable(L"CW_EXT01_HOST_MARKER"),
            HasEnvironmentVariable(L"CW_EXT01_LAUNCH_MARKER"),
            HasEnvironmentVariable(L"PATH"),
            EnvironmentEquals(L"USERPROFILE", stage), HasEnvironmentVariable(L"LOCALAPPDATA"),
            EnvironmentEquals(L"LOCALAPPDATA", stage), EnvironmentIsWithinStage(L"LOCALAPPDATA", stage),
            EnvironmentEquals(L"APPDATA", stage), HasEnvironmentVariable(L"TEMP"),
            EnvironmentEquals(L"TEMP", stage), EnvironmentIsWithinStage(L"TEMP", stage),
            HasEnvironmentVariable(L"TMP"), EnvironmentEquals(L"TMP", stage),
            EnvironmentIsWithinStage(L"TMP", stage),
            HasEnvironmentVariable(L"SystemRoot"));
        return 0;
    }
    if (argc == 3 && std::wcscmp(argv[1], L"--handle-query") == 0)
    {
        wchar_t* end = nullptr;
        const auto value = _wcstoui64(argv[2], &end, 10);
        if (!end || *end || !value) return 11;
        constexpr char marker[] = "HANDLE_QUERY_STARTED\n";
        DWORD written = 0;
        if (!WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), marker, sizeof(marker) - 1, &written, nullptr) ||
            written != sizeof(marker) - 1) return 12;
        DWORD flags = 0;
        const BOOL present = GetHandleInformation(
            reinterpret_cast<HANDLE>(static_cast<UINT_PTR>(value)), &flags);
        return present ? 42 : 50;
    }
    if (argc == 4 && std::wcscmp(argv[1], L"--events") == 0)
    {
        const auto first = _wcstoui64(argv[2], nullptr, 10);
        const auto second = _wcstoui64(argv[3], nullptr, 10);
        if (!SetEvent(reinterpret_cast<HANDLE>(static_cast<UINT_PTR>(first)))) return 50;
        if (SetEvent(reinterpret_cast<HANDLE>(static_cast<UINT_PTR>(second)))) return 51;
        return GetLastError() == ERROR_INVALID_HANDLE ? 42 : 52;
    }
    if (argc == 3 && std::wcscmp(argv[1], L"--event") == 0)
    {
        wchar_t* end = nullptr;
        const auto value = _wcstoui64(argv[2], &end, 10);
        if (!end || *end || !value) return 11;
        const BOOL ok = SetEvent(reinterpret_cast<HANDLE>(static_cast<UINT_PTR>(value)));
        if (ok) return 42;
        return GetLastError() == ERROR_INVALID_HANDLE ? 43 : 44;
    }
    if (argc == 3 && std::wcscmp(argv[1], L"--child") == 0)
    {
        wchar_t* end = nullptr;
        const auto value = _wcstoui64(argv[2], &end, 10);
        if (!end || *end || !value) return 11;
        JOBOBJECT_BASIC_ACCOUNTING_INFORMATION info{};
        const BOOL ok = QueryInformationJobObject(reinterpret_cast<HANDLE>(static_cast<UINT_PTR>(value)),
            JobObjectBasicAccountingInformation, &info, sizeof(info), nullptr);
        if (ok) return 42;
        return GetLastError() == ERROR_INVALID_HANDLE ? 43 : 44;
    }
    if (argc != 1) return 10;
    wchar_t image[32768]{};
    const DWORD size = GetModuleFileNameW(nullptr, image, static_cast<DWORD>(std::size(image)));
    if (!size || size >= std::size(image)) return 12;
    for (int inheritable = 0; inheritable <= 1; ++inheritable)
    {
        SECURITY_ATTRIBUTES security{sizeof(security), nullptr, inheritable ? TRUE : FALSE};
        HANDLE job = CreateJobObjectW(&security, nullptr);
        if (!job) return 13;
        const auto value = static_cast<unsigned long long>(reinterpret_cast<UINT_PTR>(job));
        std::wstring command = L"\"" + std::wstring(image, size) + L"\" --child " + std::to_wstring(value);
        STARTUPINFOW startup{}; startup.cb = sizeof(startup);
        PROCESS_INFORMATION process{};
        if (!CreateProcessW(image, &command[0], nullptr, nullptr, TRUE, CREATE_NO_WINDOW,
            nullptr, nullptr, &startup, &process)) { CloseHandle(job); return 14; }
        CloseHandle(process.hThread);
        DWORD code = 0;
        const DWORD wait = WaitForSingleObject(process.hProcess, 5000);
        if (wait != WAIT_OBJECT_0)
        {
            TerminateProcess(process.hProcess, 99);
            WaitForSingleObject(process.hProcess, 5000);
        }
        const BOOL gotCode = GetExitCodeProcess(process.hProcess, &code);
        CloseHandle(process.hProcess); CloseHandle(job);
        if (wait != WAIT_OBJECT_0 || !gotCode || code != (inheritable ? 42u : 43u)) return 15;
        std::printf("PASS job handle %s: child exit=%lu\n", inheritable ? "inheritable control" : "non-inheritable", code);
    }
    // An unrelated inheritable handle demonstrates the consequence of a broad
    // bInheritHandles=TRUE; the host observes the event itself, not child text.
    SECURITY_ATTRIBUTES security{sizeof(security), nullptr, TRUE};
    HANDLE event = CreateEventW(&security, TRUE, FALSE, nullptr);
    if (!event) return 16;
    const auto value = static_cast<unsigned long long>(reinterpret_cast<UINT_PTR>(event));
    std::wstring command = L"\"" + std::wstring(image, size) + L"\" --event " + std::to_wstring(value);
    STARTUPINFOW startup{}; startup.cb = sizeof(startup);
    PROCESS_INFORMATION process{};
    if (!CreateProcessW(image, &command[0], nullptr, nullptr, TRUE, CREATE_NO_WINDOW,
        nullptr, nullptr, &startup, &process)) { CloseHandle(event); return 17; }
    CloseHandle(process.hThread);
    const DWORD signalled = WaitForSingleObject(event, 5000);
    const DWORD waited = WaitForSingleObject(process.hProcess, 5000);
    if (waited != WAIT_OBJECT_0)
    {
        TerminateProcess(process.hProcess, 99);
        WaitForSingleObject(process.hProcess, 5000);
    }
    DWORD code = 0;
    const BOOL gotCode = GetExitCodeProcess(process.hProcess, &code);
    CloseHandle(process.hProcess);
    if (signalled != WAIT_OBJECT_0 || waited != WAIT_OBJECT_0 || !gotCode || code != 42) return 18;
    std::printf("PASS unrelated inherited event was signalled by child; broad inheritance is observable\n");
    if (!ResetEvent(event)) { CloseHandle(event); return 19; }
    command = L"\"" + std::wstring(image, size) + L"\" --handle-query " + std::to_wstring(value);
    PROCESS_INFORMATION queryProcess{};
    if (!CreateProcessW(image, &command[0], nullptr, nullptr, TRUE, CREATE_NO_WINDOW,
        nullptr, nullptr, &startup, &queryProcess)) { CloseHandle(event); return 20; }
    CloseHandle(queryProcess.hThread);
    const DWORD queryWait = WaitForSingleObject(queryProcess.hProcess, 5000);
    if (queryWait != WAIT_OBJECT_0) { TerminateProcess(queryProcess.hProcess, 99); WaitForSingleObject(queryProcess.hProcess, 5000); }
    DWORD queryCode = 0;
    const BOOL queryGotCode = GetExitCodeProcess(queryProcess.hProcess, &queryCode);
    const DWORD queryEventState = WaitForSingleObject(event, 0);
    CloseHandle(queryProcess.hProcess); CloseHandle(event);
    if (queryWait != WAIT_OBJECT_0 || !queryGotCode || queryCode != 42 || queryEventState != WAIT_TIMEOUT) return 21;
    std::printf("PASS inherited handle query positive control reached child and found the event handle\n");
    HANDLE allowed = CreateEventW(&security, TRUE, FALSE, nullptr);
    HANDLE excluded = CreateEventW(&security, TRUE, FALSE, nullptr);
    if (!allowed || !excluded) return 22;
    SIZE_T bytes = 0;
    InitializeProcThreadAttributeList(nullptr, 1, 0, &bytes);
    std::vector<unsigned char> storage(bytes);
    auto attrs = reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(storage.data());
    if (!bytes || !InitializeProcThreadAttributeList(attrs, 1, 0, &bytes)) return 23;
    if (!UpdateProcThreadAttribute(attrs, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST, &allowed,
        sizeof(allowed), nullptr, nullptr)) { DeleteProcThreadAttributeList(attrs); return 24; }
    STARTUPINFOEXW extended{}; extended.StartupInfo.cb = sizeof(extended); extended.lpAttributeList = attrs;
    auto number = [](HANDLE handle) { return std::to_wstring(static_cast<unsigned long long>(reinterpret_cast<UINT_PTR>(handle))); };
    std::wstring listCommand = L"\"" + std::wstring(image, size) + L"\" --events " + number(allowed) + L" " + number(excluded);
    PROCESS_INFORMATION listProcess{};
    const BOOL listCreated = CreateProcessW(image, &listCommand[0], nullptr, nullptr, TRUE,
        CREATE_NO_WINDOW | EXTENDED_STARTUPINFO_PRESENT, nullptr, nullptr, &extended.StartupInfo, &listProcess);
    DeleteProcThreadAttributeList(attrs);
    if (!listCreated) { CloseHandle(allowed); CloseHandle(excluded); return 25; }
    CloseHandle(listProcess.hThread);
    const DWORD listWait = WaitForSingleObject(listProcess.hProcess, 5000);
    if (listWait != WAIT_OBJECT_0) { TerminateProcess(listProcess.hProcess, 99); WaitForSingleObject(listProcess.hProcess, 5000); }
    DWORD listCode = 0;
    const BOOL listGotCode = GetExitCodeProcess(listProcess.hProcess, &listCode);
    const DWORD allowedState = WaitForSingleObject(allowed, 0);
    const DWORD excludedState = WaitForSingleObject(excluded, 0);
    CloseHandle(listProcess.hProcess); CloseHandle(allowed); CloseHandle(excluded);
    if (listWait != WAIT_OBJECT_0 || !listGotCode || listCode != 42 ||
        allowedState != WAIT_OBJECT_0 || excludedState != WAIT_TIMEOUT) return 26;
    std::printf("PASS explicit handle list transmits allowed event and excludes unrelated event\n");
    return 0;
}
