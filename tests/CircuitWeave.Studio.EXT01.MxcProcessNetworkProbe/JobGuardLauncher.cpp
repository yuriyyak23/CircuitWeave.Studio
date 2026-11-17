// Research only: fixed sibling payload, suspended assignment and a one-process job.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <cstdlib>
#include <cwchar>
#include <iterator>
#include <string>
#include <vector>

int wmain(int argc, wchar_t** argv)
{
    const bool breakaway = argc == 3 && (std::wcscmp(argv[1], L"--breakaway-allow") == 0 || std::wcscmp(argv[1], L"--breakaway-deny") == 0);
    if ((argc != 2 && !breakaway) || !*argv[1]) return 10;
    const bool allowBreakaway = breakaway && std::wcscmp(argv[1], L"--breakaway-allow") == 0;
    const bool killCheck = std::wcscmp(argv[1], L"--kill-check") == 0;
    const bool externalWatch = std::wcscmp(argv[1], L"--external-watch") == 0;
    if (!killCheck && !externalWatch) {
    const wchar_t* portArg = argv[breakaway ? 2 : 1];
    for (const wchar_t* p = portArg; *p; ++p)
        if (*p < L'0' || *p > L'9') return 10;
    wchar_t* end = nullptr;
    const unsigned long port = wcstoul(portArg, &end, 10);
    if (!end || *end || port < 1 || port > 65535) return 10;
    }
    wchar_t image[32768]{};
    const DWORD length = GetModuleFileNameW(nullptr, image, static_cast<DWORD>(std::size(image)));
    if (!length || length >= std::size(image)) return 11;
    std::wstring payload(image, length);
    const auto slash = payload.find_last_of(L"\\/");
    if (slash == std::wstring::npos) return 11;
    payload.resize(slash + 1);
    payload += L"probe.exe";

    HANDLE job = CreateJobObjectW(nullptr, nullptr);
    if (!job) return 12;
    JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
    limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_ACTIVE_PROCESS | JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
    if (allowBreakaway) limits.BasicLimitInformation.LimitFlags |= JOB_OBJECT_LIMIT_BREAKAWAY_OK;
    limits.BasicLimitInformation.ActiveProcessLimit = 1;
    if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, &limits, sizeof(limits)))
    { CloseHandle(job); return 13; }

    // Duplicate only the three standard streams as inheritable.  An explicit
    // handle list prevents unrelated inheritable handles from leaking to payload.
    HANDLE streams[3]{};
    SECURITY_ATTRIBUTES inheritable{sizeof(inheritable), nullptr, TRUE};
    streams[0] = CreateFileW(L"NUL", GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
        &inheritable, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (streams[0] == INVALID_HANDLE_VALUE) { CloseHandle(job); return 20; }
    for (int i = 1; i < 3; ++i)
    {
        const HANDLE original = GetStdHandle(i == 1 ? STD_OUTPUT_HANDLE : STD_ERROR_HANDLE);
        if (!original || original == INVALID_HANDLE_VALUE ||
            !DuplicateHandle(GetCurrentProcess(), original, GetCurrentProcess(), &streams[i],
                0, TRUE, DUPLICATE_SAME_ACCESS))
        {
            for (HANDLE stream : streams) if (stream && stream != INVALID_HANDLE_VALUE) CloseHandle(stream);
            CloseHandle(job); return 21;
        }
    }
    SIZE_T attributeBytes = 0;
    InitializeProcThreadAttributeList(nullptr, 1, 0, &attributeBytes);
    std::vector<unsigned char> attributeStorage(attributeBytes);
    auto attributes = reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(attributeStorage.data());
    if (!attributeBytes || !InitializeProcThreadAttributeList(attributes, 1, 0, &attributeBytes))
    { for (HANDLE stream : streams) CloseHandle(stream); CloseHandle(job); return 22; }
    if (!UpdateProcThreadAttribute(attributes, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST,
        streams, sizeof(streams), nullptr, nullptr))
    { DeleteProcThreadAttributeList(attributes); for (HANDLE stream : streams) CloseHandle(stream); CloseHandle(job); return 23; }
    STARTUPINFOEXW startup{};
    startup.StartupInfo.cb = sizeof(startup);
    startup.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
    startup.StartupInfo.hStdInput = streams[0];
    startup.StartupInfo.hStdOutput = streams[1];
    startup.StartupInfo.hStdError = streams[2];
    startup.lpAttributeList = attributes;
    PROCESS_INFORMATION process{};
    std::wstring command = L"\"" + payload + L"\" " + ((killCheck || externalWatch) ? L"--wait" : (breakaway ? (std::wstring(L"--breakaway ") + argv[2]) : std::wstring(argv[1])));
    const BOOL created = CreateProcessW(payload.c_str(), &command[0], nullptr, nullptr, TRUE,
        CREATE_SUSPENDED | CREATE_NO_WINDOW | EXTENDED_STARTUPINFO_PRESENT,
        nullptr, nullptr, &startup.StartupInfo, &process);
    DeleteProcThreadAttributeList(attributes);
    for (HANDLE stream : streams) CloseHandle(stream);
    if (!created) { CloseHandle(job); return 14; }
    if (!AssignProcessToJobObject(job, process.hProcess))
    {
        TerminateProcess(process.hProcess, 15);
        WaitForSingleObject(process.hProcess, 5000);
        CloseHandle(process.hThread); CloseHandle(process.hProcess); CloseHandle(job); return 15;
    }
    if (ResumeThread(process.hThread) == static_cast<DWORD>(-1))
    {
        TerminateJobObject(job, 16);
        WaitForSingleObject(process.hProcess, 5000);
        CloseHandle(process.hThread); CloseHandle(process.hProcess); CloseHandle(job); return 16;
    }
    CloseHandle(process.hThread);
    if (externalWatch)
    {
        if (WaitForSingleObject(process.hProcess, 200) != WAIT_TIMEOUT)
        { CloseHandle(process.hProcess); CloseHandle(job); return 18; }
        std::printf("payload_pid=%lu\n", process.dwProcessId);
        std::fflush(stdout);
        WaitForSingleObject(process.hProcess, 30000);
        CloseHandle(process.hProcess); CloseHandle(job); return 0;
    }
    if (killCheck)
    {
        if (WaitForSingleObject(process.hProcess, 200) != WAIT_TIMEOUT)
        { CloseHandle(process.hProcess); CloseHandle(job); return 18; }
        CloseHandle(job);
        const DWORD wait = WaitForSingleObject(process.hProcess, 5000);
        DWORD exitCode = STILL_ACTIVE;
        const BOOL gotExit = GetExitCodeProcess(process.hProcess, &exitCode);
        CloseHandle(process.hProcess);
        if (wait != WAIT_OBJECT_0 || !gotExit || exitCode == STILL_ACTIVE || exitCode == 43) return 19;
        std::printf("PASS kill-on-close terminated observed payload; exit=%lu\n", exitCode);
        return 0;
    }
    DWORD code = 17;
    if (WaitForSingleObject(process.hProcess, 10000) == WAIT_OBJECT_0)
        GetExitCodeProcess(process.hProcess, &code);
    else
    {
        TerminateJobObject(job, 17);
        WaitForSingleObject(process.hProcess, 5000);
    }
    CloseHandle(process.hProcess);
    CloseHandle(job);
    return static_cast<int>(code);
}
