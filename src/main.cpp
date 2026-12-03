#include "app.h"
#include <objbase.h>
AppState g_app;
static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    switch (msg) {
        case WM_CREATE:
            CreateUi(hwnd);
            return 0;
        case WM_SIZE:
            LayoutUi();
            return 0;
        case WM_GETMINMAXINFO: {
            MINMAXINFO* mm = (MINMAXINFO*)lp;
            int dpi = GetWindowDpi(hwnd);
            mm->ptMinTrackSize.x = MulDiv(820, dpi, 96);
            mm->ptMinTrackSize.y = MulDiv(640, dpi, 96);
            return 0;
        }
        case WM_DPICHANGED: {
            RECT* r = (RECT*)lp;
            SetWindowPos(hwnd, NULL, r->left, r->top, r->right - r->left, r->bottom - r->top, SWP_NOZORDER | SWP_NOACTIVATE);
            UpdateDpi(hwnd);
            return 0;
        }
        case WM_COMMAND:
            HandleCommand(LOWORD(wp));
            return 0;
        case WM_NOTIFY:
            HandleTreeNotify((LPNMHDR)lp);
            return 0;
        case WM_APP_EVENT:
            HandleUiEvent((UiEvent*)lp);
            return 0;
        case WM_APP_INIT:
            ApplyRootChecks();
            UpdateFreeSpaceLabel();
            ScanStart();
            SetWindowTextW(g_app.status, L"正在计算目录大小...");
            return 0;
        case WM_CLOSE: {
            if (g_app.busy) {
                int r = MessageBoxW(hwnd, L"备份正在进行，确定取消并退出吗�?, L"确认", MB_YESNO | MB_ICONQUESTION);
                if (r != IDYES) return 0;
                OnCancel();
                if (g_app.workerThread) WaitForSingleObject(g_app.workerThread, 3000);
            }
            ScanCancel();
            SaveConfig();
            if (g_app.workerThread) {
                CloseHandle(g_app.workerThread);
                g_app.workerThread = NULL;
            }
            DestroyWindow(hwnd);
            return 0;
        }
        case WM_DESTROY:
            if (g_app.uiFont) DeleteObject(g_app.uiFont);
            if (g_app.monoFont) DeleteObject(g_app.monoFont);
            PostQuitMessage(0);
            return 0;
        default:
            break;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}
int WINAPI WinMain(HINSTANCE hInst, HINSTANCE, LPSTR, int) {
    if (!IsElevated()) {
        RelaunchElevated();
        return 0;
    }
    SetDpiAware();
    EnableBackupPrivilege();
    INITCOMMONCONTROLSEX icc = {};
    icc.dwSize = sizeof(icc);
    icc.dwICC = ICC_LISTVIEW_CLASSES | ICC_PROGRESS_CLASS | ICC_STANDARD_CLASSES;
    InitCommonControlsEx(&icc);
    CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
    g_app.exeDir = GetExeDir();
    BuildRoots();
    LoadConfig();
    SaveConfig();
    WNDCLASSEXW wc = {};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = WndProc;
    wc.hInstance = hInst;
    wc.hCursor = LoadCursorW(NULL, IDC_ARROW);
    wc.hbrBackground = (HBRUSH)(COLOR_BTNFACE + 1);
    wc.lpszClassName = L"WinRemainTool";
    HICON appIcon = (HICON)LoadImageW(hInst, MAKEINTRESOURCEW(1), IMAGE_ICON, 0, 0, LR_DEFAULTSIZE | LR_SHARED);
    wc.hIcon = appIcon;
    wc.hIconSm = appIcon;
    RegisterClassExW(&wc);
    HWND hwnd = CreateWindowExW(0, L"WinRemainTool", L"WinRemain", WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN, CW_USEDEFAULT, CW_USEDEFAULT, 960, 720, NULL, NULL, hInst, NULL);
    if (!hwnd) return 1;
    ShowWindow(hwnd, SW_SHOW);
    UpdateWindow(hwnd);
    PostMessageW(hwnd, WM_APP_INIT, 0, 0);
    MSG msg;
    while (GetMessageW(&msg, NULL, 0, 0) > 0) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    CoUninitialize();
    return 0;
}
