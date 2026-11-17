// Opt-in research fixture. No production isolation guarantee is claimed.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <string>

int wmain(int argc, wchar_t** argv)
{
    if (argc != 2 || (std::wstring(argv[1]) != L"--version" && std::wstring(argv[1]) != L"--lsp")) return 9;
    wchar_t image[32768]{};
    DWORD length = GetModuleFileNameW(nullptr, image, static_cast<DWORD>(std::size(image)));
    if (length == 0 || length >= std::size(image)) return 8;
    std::wstring executable(image, length);
    auto slash = executable.find_last_of(L"\\/");
    if (slash == std::wstring::npos) return 8;
    executable.resize(slash + 1);
    executable += L"payload.exe";
    HANDLE job = CreateJobObjectW(nullptr, nullptr);
    if (!job) { std::fprintf(stderr, "job create=%lu\n", GetLastError()); return 10; }
    JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
    limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_ACTIVE_PROCESS | JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
    limits.BasicLimitInformation.ActiveProcessLimit = 1;
    if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, &limits, sizeof(limits)))
    { std::fprintf(stderr, "job limits=%lu\n", GetLastError()); CloseHandle(job); return 11; }
    STARTUPINFOW startup{};
    startup.cb = sizeof(startup);
    startup.dwFlags = STARTF_USESTDHANDLES;
    startup.hStdInput = GetStdHandle(STD_INPUT_HANDLE);
    startup.hStdOutput = GetStdHandle(STD_OUTPUT_HANDLE);
    startup.hStdError = GetStdHandle(STD_ERROR_HANDLE);
    PROCESS_INFORMATION process{};
    std::wstring command = L"\"" + executable + L"\"";
    if (std::wstring(argv[1]) == L"--version") command += L" --version";
    if (!CreateProcessW(executable.c_str(), command.data(), nullptr, nullptr, TRUE,
        CREATE_SUSPENDED | CREATE_NO_WINDOW, nullptr, nullptr, &startup, &process))
    { std::fprintf(stderr, "payload create=%lu\n", GetLastError()); CloseHandle(job); return 12; }
    if (!AssignProcessToJobObject(job, process.hProcess))
    {
        std::fprintf(stderr, "job assign=%lu\n", GetLastError());
        TerminateProcess(process.hProcess, 13);
        CloseHandle(process.hThread); CloseHandle(process.hProcess); CloseHandle(job); return 13;
    }
    std::fprintf(stderr, "CW_TEST_PAYLOAD_PID=%lu\n", process.dwProcessId);
    std::fflush(stderr);
    if (ResumeThread(process.hThread) == static_cast<DWORD>(-1))
    { std::fprintf(stderr, "resume=%lu\n", GetLastError()); TerminateProcess(process.hProcess, 14); }
    CloseHandle(process.hThread);
    if (WaitForSingleObject(process.hProcess, 10000) != WAIT_OBJECT_0)
    { TerminateJobObject(job, 15); CloseHandle(process.hProcess); CloseHandle(job); return 15; }
    DWORD code = 0;
    GetExitCodeProcess(process.hProcess, &code);
    CloseHandle(process.hProcess);
    CloseHandle(job);
    return static_cast<int>(code);
}
