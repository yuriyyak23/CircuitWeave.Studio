// Research fixture only. Not a production broker or a general-purpose launcher.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <vector>

int wmain()
{
    std::fprintf(stderr, "launcher started\n");
    SIZE_T size = 0;
    InitializeProcThreadAttributeList(nullptr, 1, 0, &size);
    std::vector<unsigned char> storage(size);
    auto attributes = reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(storage.data());
    if (!InitializeProcThreadAttributeList(attributes, 1, 0, &size)) return 10;
    DWORD policy = PROCESS_CREATION_CHILD_PROCESS_RESTRICTED;
    if (!UpdateProcThreadAttribute(attributes, 0, PROC_THREAD_ATTRIBUTE_CHILD_PROCESS_POLICY,
        &policy, sizeof(policy), nullptr, nullptr)) { DeleteProcThreadAttributeList(attributes); return 11; }
    STARTUPINFOEXW startup{};
    startup.StartupInfo.cb = sizeof(startup);
    startup.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
    startup.StartupInfo.hStdInput = GetStdHandle(STD_INPUT_HANDLE);
    startup.StartupInfo.hStdOutput = GetStdHandle(STD_OUTPUT_HANDLE);
    startup.StartupInfo.hStdError = GetStdHandle(STD_ERROR_HANDLE);
    startup.lpAttributeList = attributes;
    PROCESS_INFORMATION process{};
    wchar_t command[] = L"payload.exe --version";
    BOOL created = CreateProcessW(L"payload.exe", command, nullptr, nullptr, TRUE,
        EXTENDED_STARTUPINFO_PRESENT | CREATE_NO_WINDOW, nullptr, nullptr,
        &startup.StartupInfo, &process);
    DWORD error = created ? 0 : GetLastError();
    DeleteProcThreadAttributeList(attributes);
    if (!created) { std::fprintf(stderr, "payload start error=%lu\n", error); return 12; }
    std::fprintf(stderr, "payload started\n");
    CloseHandle(process.hThread);
    if (WaitForSingleObject(process.hProcess, 10000) != WAIT_OBJECT_0)
    {
        TerminateProcess(process.hProcess, 13);
        WaitForSingleObject(process.hProcess, 5000);
        CloseHandle(process.hProcess);
        return 13;
    }
    DWORD exitCode = 0;
    GetExitCodeProcess(process.hProcess, &exitCode);
    CloseHandle(process.hProcess);
    return static_cast<int>(exitCode);
}
