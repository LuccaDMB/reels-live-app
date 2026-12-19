#![windows_subsystem = "windows"]

use std::{
    env, fs,
    mem::size_of,
    path::PathBuf,
    ptr,
    sync::mpsc,
};

use webview2_com::{
    CoTaskMemPWSTR, CoreWebView2EnvironmentOptions, CreateCoreWebView2ControllerCompletedHandler,
    CreateCoreWebView2EnvironmentCompletedHandler, Microsoft::Web::WebView2::Win32::*,
    WebMessageReceivedEventHandler,
};
use windows::{
    core::*,
    Win32::{
        Foundation::*,
        Graphics::Gdi::*,
        System::{Com::*, DataExchange::*, LibraryLoader::*, Memory::*, Threading::*},
        UI::{
            HiDpi::*,
            Shell::*,
            WindowsAndMessaging::*,
        },
    },
};

const WM_TRAY: u32 = WM_APP + 1;
const WIN_W_LOGICAL: i32 = 340;
const WIN_H_LOGICAL: i32 = 300;
const TRAY_ICON_ID: u32 = 1;
const ICON_RESOURCE_ID: usize = 1;

static mut APP: *mut App = ptr::null_mut();

unsafe fn app_ref() -> &'static mut App {
    &mut *APP
}

struct Config {
    viewer_id: String,
    x: Option<i32>,
    y: Option<i32>,
}

struct App {
    hwnd: HWND,
    controller: Option<ICoreWebView2Controller>,
    webview: Option<ICoreWebView2>,
    tray_ok: bool,
    tray_icon: HICON,
    config: Config,
    config_path: PathBuf,
    want_show: bool,
    hidden_by_user: bool,
    window_visible: bool,
    dragging: bool,
    drag_dx: i32,
    drag_dy: i32,
    sys_scale: f32,
}

fn pcw(h: &HSTRING) -> PCWSTR {
    PCWSTR::from_raw(h.as_ptr())
}

fn config_path() -> PathBuf {
    let base = env::var_os("APPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(env::temp_dir);
    base.join("ReelsLiveOverlay").join("config.txt")
}

fn load_config(path: &PathBuf) -> Config {
    let mut cfg = Config {
        viewer_id: String::new(),
        x: None,
        y: None,
    };
    if let Ok(text) = fs::read_to_string(path) {
        for line in text.lines() {
            let Some((k, v)) = line.split_once('=') else { continue };
            match k.trim() {
                "id" => {
                    cfg.viewer_id = v
                        .trim()
                        .chars()
                        .filter(|c| c.is_ascii_alphanumeric() || *c == '-')
                        .take(24)
                        .collect();
                }
                "x" => cfg.x = v.trim().parse().ok(),
                "y" => cfg.y = v.trim().parse().ok(),
                _ => {}
            }
        }
    }
    cfg
}

fn save_config(app: &App) {
    let Some(dir) = app.config_path.parent() else { return };
    let _ = fs::create_dir_all(dir);
    let text = format!(
        "id={}\nx={}\ny={}\n",
        app.config.viewer_id,
        app.config.x.map(|v| v.to_string()).unwrap_or_default(),
        app.config.y.map(|v| v.to_string()).unwrap_or_default()
    );
    let _ = fs::write(&app.config_path, text);
}

fn json_safe(s: &str) -> String {
    s.chars()
        .filter(|c| c.is_ascii_alphanumeric() || *c == '-' || *c == '_')
        .collect()
}

fn build_html(cfg: &Config, sys_scale: f32) -> String {
    let model = include_str!("../web/index.html");
    let css = include_str!("../web/overlay.css");
    let js = include_str!("../web/overlay.js");
    let peerjs = include_str!("../web/vendor/peerjs.min.js");
    let host_id = env::var("REELSLIVE_OVERLAY_HOST_ID")
        .ok()
        .map(|s| json_safe(s.trim()))
        .filter(|s| !s.is_empty())
        .unwrap_or_else(|| "reelslive-luccadmb-main".to_string());
    let boot = format!(
        "window.__RL_BOOT__ = {{\"viewerId\":\"{}\",\"hostId\":\"{}\",\"sysScale\":{:.4}}};",
        json_safe(&cfg.viewer_id),
        json_safe(&host_id),
        sys_scale
    );
    model
        .replace("/*__CSS__*/", css)
        .replace("/*__BOOT__*/", &boot)
        .replace("/*__PEERJS__*/", peerjs)
        .replace("/*__JS__*/", js)
}

fn load_icon(hinst: HINSTANCE, small: bool) -> HICON {
    unsafe {
        let (cx, cy) = if small {
            (GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON))
        } else {
            (GetSystemMetrics(SM_CXICON), GetSystemMetrics(SM_CYICON))
        };
        match LoadImageW(
            Some(hinst),
            PCWSTR(ICON_RESOURCE_ID as *const u16),
            IMAGE_ICON,
            cx,
            cy,
            LR_DEFAULTCOLOR,
        ) {
            Ok(h) => HICON(h.0),
            Err(_) => LoadIconW(Some(hinst), PCWSTR(ICON_RESOURCE_ID as *const u16)).unwrap_or_default(),
        }
    }
}

fn notify_data(hwnd: HWND, icon: HICON) -> NOTIFYICONDATAW {
    let mut nid = NOTIFYICONDATAW::default();
    nid.cbSize = size_of::<NOTIFYICONDATAW>() as u32;
    nid.hWnd = hwnd;
    nid.uID = TRAY_ICON_ID;
    nid.uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP;
    nid.uCallbackMessage = WM_TRAY;
    nid.hIcon = icon;
    let tip: Vec<u16> = "Reels Live Overlay — clique: mostrar/ocultar • direito: menu"
        .encode_utf16()
        .collect();
    let n = tip.len().min(nid.szTip.len() - 1);
    nid.szTip[..n].copy_from_slice(&tip[..n]);
    nid
}

fn add_tray(hwnd: HWND, icon: HICON) -> bool {
    let nid = notify_data(hwnd, icon);
    unsafe { Shell_NotifyIconW(NIM_ADD, &nid).as_bool() }
}

fn remove_tray(hwnd: HWND, icon: HICON) {
    let nid = notify_data(hwnd, icon);
    unsafe {
        let _ = Shell_NotifyIconW(NIM_DELETE, &nid);
    }
}

fn push_tray_state(app: &App) {
    let Some(wv) = &app.webview else { return };
    let h = HSTRING::from(if app.hidden_by_user {
        "trayhidden|1"
    } else {
        "trayhidden|0"
    });
    unsafe {
        let _ = wv.PostWebMessageAsString(pcw(&h));
    }
}

fn sync_visibility(app: &mut App) {
    let visible = app.want_show && !app.hidden_by_user;
    unsafe {
        if visible && !app.window_visible {
            let _ = ShowWindow(app.hwnd, SW_SHOWNOACTIVATE);
            let _ = SetWindowPos(
                app.hwnd,
                Some(HWND_TOPMOST),
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW,
            );
            app.window_visible = true;
        } else if !visible && app.window_visible {
            let _ = ShowWindow(app.hwnd, SW_HIDE);
            app.window_visible = false;
        }
    }
}

fn toggle_hidden(app: &mut App) {
    app.hidden_by_user = !app.hidden_by_user;
    push_tray_state(app);
    sync_visibility(app);
}

fn show_tray_menu(app: &mut App) {
    unsafe {
        let Ok(menu) = CreatePopupMenu() else { return };
        let show_label = HSTRING::from(if app.hidden_by_user {
            "Mostrar dock"
        } else {
            "Ocultar dock"
        });
        let _ = AppendMenuW(menu, MF_STRING, 1, pcw(&show_label));
        let _ = AppendMenuW(menu, MF_SEPARATOR, 0, PCWSTR::null());
        let quit_label = HSTRING::from("Sair");
        let _ = AppendMenuW(menu, MF_STRING, 2, pcw(&quit_label));
        let mut pt = POINT::default();
        let _ = GetCursorPos(&mut pt);
        let _ = SetForegroundWindow(app.hwnd);
        let cmd = TrackPopupMenu(
            menu,
            TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY,
            pt.x,
            pt.y,
            Some(0),
            app.hwnd,
            None,
        );
        let _ = PostMessageW(Some(app.hwnd), WM_NULL, WPARAM(0), LPARAM(0));
        let _ = DestroyMenu(menu);
        match cmd.0 {
            1 => toggle_hidden(app),
            2 => {
                let _ = DestroyWindow(app.hwnd);
            }
            _ => {}
        }
    }
}

fn apply_region(app: &App, spec: &str) {
    unsafe {
        let empty = CreateRectRgn(0, 0, 0, 0);
        let rgn = empty;
        let mut any = false;
        for part in spec.split(';') {
            let nums: Vec<i32> = part
                .split(',')
                .filter_map(|s| s.trim().parse::<i32>().ok())
                .collect();
            if nums.len() < 5 {
                continue;
            }
            let (x, y, w, h, r) = (nums[0], nums[1], nums[2], nums[3], nums[4].max(0));
            if w <= 0 || h <= 0 {
                continue;
            }
            let piece = if r > 0 {
                CreateRoundRectRgn(x, y, x + w + 1, y + h + 1, r * 2, r * 2)
            } else {
                CreateRectRgn(x, y, x + w, y + h)
            };
            let _ = CombineRgn(Some(rgn), Some(rgn), Some(piece), RGN_OR);
            let _ = DeleteObject(HGDIOBJ(piece.0));
            any = true;
        }
        if any {
            let _ = SetWindowRgn(app.hwnd, Some(rgn), true);
        } else {
            // Empty region: window has no visible/hit-testable pixels until the dock is live.
            let _ = SetWindowRgn(app.hwnd, Some(rgn), true);
        }
    }
}

fn drag_start(app: &mut App) {
    unsafe {
        let mut pt = POINT::default();
        let mut rc = RECT::default();
        if GetCursorPos(&mut pt).is_ok() && GetWindowRect(app.hwnd, &mut rc).is_ok() {
            app.drag_dx = pt.x - rc.left;
            app.drag_dy = pt.y - rc.top;
            app.dragging = true;
        }
    }
}

fn drag_move(app: &mut App) {
    if !app.dragging {
        return;
    }
    unsafe {
        let mut pt = POINT::default();
        if GetCursorPos(&mut pt).is_ok() {
            let _ = SetWindowPos(
                app.hwnd,
                None,
                pt.x - app.drag_dx,
                pt.y - app.drag_dy,
                0,
                0,
                SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE,
            );
        }
    }
}

fn drag_end(app: &mut App) {
    if !app.dragging {
        return;
    }
    app.dragging = false;
    unsafe {
        let mut rc = RECT::default();
        if GetWindowRect(app.hwnd, &mut rc).is_ok() {
            app.config.x = Some(rc.left);
            app.config.y = Some(rc.top);
            save_config(app);
        }
    }
}

fn open_url(url: &str) {
    if !url.starts_with("https://www.instagram.com/") {
        return;
    }
    let url_h = HSTRING::from(url);
    let op = HSTRING::from("open");
    unsafe {
        let _ = ShellExecuteW(
            None,
            pcw(&op),
            pcw(&url_h),
            PCWSTR::null(),
            PCWSTR::null(),
            SW_SHOWNORMAL,
        );
    }
}

fn copy_text(hwnd: HWND, text: &str) {
    unsafe {
        if OpenClipboard(Some(hwnd)).is_err() {
            return;
        }
        let _ = EmptyClipboard();
        let wide: Vec<u16> = text.encode_utf16().chain(std::iter::once(0)).collect();
        let bytes = wide.len() * size_of::<u16>();
        if let Ok(hmem) = GlobalAlloc(GMEM_MOVEABLE, bytes) {
            let p = GlobalLock(hmem) as *mut u16;
            if !p.is_null() {
                ptr::copy_nonoverlapping(wide.as_ptr(), p, wide.len());
                let _ = GlobalUnlock(hmem);
                if SetClipboardData(13u32, Some(HANDLE(hmem.0))).is_err() {
                    let _ = GlobalFree(Some(hmem));
                }
            } else {
                let _ = GlobalFree(Some(hmem));
            }
        }
        let _ = CloseClipboard();
    }
}

fn handle_message(app: &mut App, msg: &str) {
    if let Some(rest) = msg.strip_prefix("show|") {
        app.want_show = rest == "1";
        sync_visibility(app);
    } else if let Some(rest) = msg.strip_prefix("region|") {
        apply_region(app, rest);
    } else if msg == "dragstart" {
        drag_start(app);
    } else if msg == "dragmove" {
        drag_move(app);
    } else if msg == "dragend" {
        drag_end(app);
    } else if let Some(url) = msg.strip_prefix("open|") {
        open_url(url);
    } else if let Some(text) = msg.strip_prefix("copy|") {
        copy_text(app.hwnd, text);
    } else if let Some(id) = msg.strip_prefix("saveid|") {
        let clean = json_safe(id);
        if !clean.is_empty() {
            app.config.viewer_id = clean.chars().take(24).collect();
            save_config(app);
        }
    }
}

fn init_webview(app: &mut App, w: i32, h: i32) -> webview2_com::Result<()> {
    unsafe {
        let udf_dir = env::var_os("LOCALAPPDATA")
            .map(PathBuf::from)
            .unwrap_or_else(env::temp_dir)
            .join("ReelsLiveOverlay")
            .join("WebView2");
        let _ = fs::create_dir_all(&udf_dir);
        let udf_h = HSTRING::from(udf_dir.to_string_lossy().to_string());

        let options = CoreWebView2EnvironmentOptions::default();
        let mut args = String::from(
            "--disable-features=msWebOOUI,msPdfOOUI,msSmartScreenProtection \
             --disable-background-timer-throttling --disable-backgrounding-occluded-windows \
             --disable-renderer-backgrounding --autoplay-policy=no-user-gesture-required",
        );
        let debug_port = env::var("REELSLIVE_OVERLAY_DEBUG_PORT").ok().map(|p| {
            p.chars().filter(|c| c.is_ascii_digit()).collect::<String>()
        });
        if let Some(p) = debug_port.as_deref() {
            if !p.is_empty() {
                args.push_str(&format!(" --remote-debugging-port={p}"));
            }
        }
        options.set_additional_browser_arguments(args);
        options.set_are_browser_extensions_enabled(false);
        let opts_iface: ICoreWebView2EnvironmentOptions = options.into();

        let environment = {
            let (tx, rx) = mpsc::channel();
            CreateCoreWebView2EnvironmentCompletedHandler::wait_for_async_operation(
                Box::new(move |handler| {
                    CreateCoreWebView2EnvironmentWithOptions(
                        None,
                        pcw(&udf_h),
                        &opts_iface,
                        &handler,
                    )
                    .map_err(webview2_com::Error::WindowsError)
                }),
                Box::new(move |error_code, environment| {
                    error_code?;
                    let _ = tx.send(environment);
                    Ok(())
                }),
            )?;
            rx.recv()
                .map_err(|_| webview2_com::Error::SendError)?
                .ok_or_else(|| windows::core::Error::from(E_POINTER))?
        };

        let controller = {
            let (tx, rx) = mpsc::channel();
            let hwnd = app.hwnd;
            let env_clone = environment.clone();
            CreateCoreWebView2ControllerCompletedHandler::wait_for_async_operation(
                Box::new(move |handler| {
                    env_clone
                        .CreateCoreWebView2Controller(hwnd, &handler)
                        .map_err(webview2_com::Error::WindowsError)
                }),
                Box::new(move |error_code, controller| {
                    error_code?;
                    let _ = tx.send(controller);
                    Ok(())
                }),
            )?;
            rx.recv()
                .map_err(|_| webview2_com::Error::SendError)?
                .ok_or_else(|| windows::core::Error::from(E_POINTER))?
        };

        controller.SetBounds(RECT {
            left: 0,
            top: 0,
            right: w,
            bottom: h,
        })?;
        let _ = controller.SetIsVisible(true);
        if let Ok(c2) = controller.cast::<ICoreWebView2Controller2>() {
            let _ = c2.SetDefaultBackgroundColor(COREWEBVIEW2_COLOR {
                A: 0,
                R: 0,
                G: 0,
                B: 0,
            });
        }

        let webview: ICoreWebView2 = controller.CoreWebView2()?;
        if let Ok(settings) = webview.Settings() {
            let _ = settings.SetAreDefaultContextMenusEnabled(false);
            let _ = settings.SetAreDevToolsEnabled(debug_port.is_some());
            let _ = settings.SetIsStatusBarEnabled(false);
            let _ = settings.SetIsZoomControlEnabled(false);
            
            let _ = settings.SetIsBuiltInErrorPageEnabled(false);


        }

        let mut token = 0;
        webview.add_WebMessageReceived(
            &WebMessageReceivedEventHandler::create(Box::new(|_wv, args| {
                if let Some(args) = args {
                    let mut s = PWSTR(ptr::null_mut());
                    if args.TryGetWebMessageAsString(&mut s).is_ok() {
                        let msg = CoTaskMemPWSTR::from(s).to_string();
                        let a = app_ref();
                        handle_message(a, &msg);
                    }
                }
                Ok(())
            })),
            &mut token,
        )?;

        let html_h = HSTRING::from(build_html(&app.config, app.sys_scale));
        webview.NavigateToString(pcw(&html_h))?;

        app.controller = Some(controller);
        app.webview = Some(webview);
        Ok(())
    }
}

unsafe extern "system" fn window_proc(hwnd: HWND, msg: u32, w_param: WPARAM, l_param: LPARAM) -> LRESULT {
    unsafe {
        if APP.is_null() {
            return DefWindowProcW(hwnd, msg, w_param, l_param);
        }
        let a = app_ref();
        match msg {
            WM_SIZE => {
                if let Some(controller) = &a.controller {
                    let mut rc = RECT::default();
                    let _ = GetClientRect(hwnd, &mut rc);
                    let _ = controller.SetBounds(rc);
                }
                LRESULT(0)
            }
            WM_DPICHANGED => {
                let suggested = &*(l_param.0 as *const RECT);
                let _ = SetWindowPos(
                    hwnd,
                    None,
                    suggested.left,
                    suggested.top,
                    suggested.right - suggested.left,
                    suggested.bottom - suggested.top,
                    SWP_NOZORDER | SWP_NOACTIVATE,
                );
                LRESULT(0)
            }
            WM_ERASEBKGND => LRESULT(1),
            WM_TRAY => {
                let event = (l_param.0 & 0xFFFF) as u32;
                match event {
                    WM_LBUTTONUP | WM_LBUTTONDBLCLK => toggle_hidden(a),
                    WM_RBUTTONUP | WM_CONTEXTMENU => show_tray_menu(a),
                    _ => {}
                }
                LRESULT(0)
            }
            WM_CLOSE => {
                let _ = DestroyWindow(hwnd);
                LRESULT(0)
            }
            WM_DESTROY => {
                if a.tray_ok {
                    remove_tray(hwnd, a.tray_icon);
                    a.tray_ok = false;
                }
                if let Some(controller) = a.controller.take() {
                    let _ = controller.Close();
                }
                a.webview = None;
                PostQuitMessage(0);
                LRESULT(0)
            }
            _ => DefWindowProcW(hwnd, msg, w_param, l_param),
        }
    }
}

fn default_position(w: i32, h: i32) -> (i32, i32) {
    unsafe {
        let mut work = RECT::default();
        let ok = SystemParametersInfoW(
            SPI_GETWORKAREA,
            0,
            Some(&mut work as *mut RECT as *mut std::ffi::c_void),
            SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS(0),
        )
        .is_ok();
        if ok && work.right > work.left {
            (
                work.right - w,
                work.top + (work.bottom - work.top - h) / 2,
            )
        } else {
            let sw = GetSystemMetrics(SM_CXSCREEN);
            let sh = GetSystemMetrics(SM_CYSCREEN);
            (sw - w, (sh - h) / 2)
        }
    }
}

fn on_screen(x: i32, y: i32, w: i32, h: i32) -> bool {
    unsafe {
        let rc = RECT {
            left: x,
            top: y,
            right: x + w,
            bottom: y + h,
        };
        !MonitorFromRect(&rc, MONITOR_DEFAULTTONULL).is_invalid()
    }
}

fn run() -> Result<()> {
    unsafe {
        let _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        let _ = CoInitializeEx(None, COINIT_APARTMENTTHREADED);

        // Single instance: a second launch while the tray app is already running exits quietly
        // (two processes cannot share the same WebView2 user data folder).
        let _instance_mutex = match CreateMutexW(None, false, w!("Local\\ReelsLiveOverlay_SingleInstance")) {
            Ok(h) => {
                if GetLastError() == ERROR_ALREADY_EXISTS {
                    return Ok(());
                }
                Some(h)
            }
            Err(_) => None,
        };

        let hinst: HINSTANCE = GetModuleHandleW(None)?.into();
        let dpi = GetDpiForSystem();
        let scale = if dpi >= 72 { (dpi as f32 / 96.0).clamp(0.5, 4.0) } else { 1.0 };
        let w = (WIN_W_LOGICAL as f32 * scale).round() as i32;
        let h = (WIN_H_LOGICAL as f32 * scale).round() as i32;

        let cfg_path = config_path();
        let config = load_config(&cfg_path);
        let (def_x, def_y) = default_position(w, h);
        let (x, y) = match (config.x, config.y) {
            (Some(cx), Some(cy)) if on_screen(cx, cy, w, h) => (cx, cy),
            _ => (def_x, def_y),
        };

        let hicon = load_icon(hinst, false);
        let hicon_sm = load_icon(hinst, true);
        let hcursor = LoadCursorW(None, IDC_ARROW).unwrap_or_default();
        let class_name = w!("ReelsLiveOverlayWindow");
        let wc = WNDCLASSW {
            style: CS_HREDRAW | CS_VREDRAW,
            lpfnWndProc: Some(window_proc),
            hInstance: hinst,
            hIcon: hicon,
            hCursor: hcursor,
            hbrBackground: HBRUSH::default(),
            lpszClassName: class_name,
            ..Default::default()
        };
        RegisterClassW(&wc);

        let hwnd = CreateWindowExW(
            WS_EX_TOOLWINDOW | WS_EX_TOPMOST,
            class_name,
            w!("Reels Live Overlay"),
            WS_POPUP,
            x,
            y,
            w,
            h,
            None,
            None,
            Some(hinst),
            None,
        )?;

        let mut app_box = Box::new(App {
            hwnd,
            controller: None,
            webview: None,
            tray_ok: false,
            tray_icon: hicon_sm,
            config,
            config_path: cfg_path,
            want_show: false,
            hidden_by_user: false,
            window_visible: false,
            dragging: false,
            drag_dx: 0,
            drag_dy: 0,
            sys_scale: scale,
        });
        APP = &mut *app_box as *mut App;
        let a = app_ref();

        if let Err(err) = init_webview(a, w, h) {
            if let Some(dir) = a.config_path.parent() {
                let _ = fs::create_dir_all(dir);
                let _ = fs::write(dir.join("error.log"), format!("init_webview failed: {err:?}\n"));
            }
            let text = HSTRING::from(format!(
                "Não foi possível iniciar o WebView2 Runtime.\n\nInstale o Microsoft Edge WebView2 Runtime e abra o app novamente.\n\nDetalhe: {err:?}"
            ));
            let cap = HSTRING::from("Reels Live Overlay");
            MessageBoxW(None, pcw(&text), pcw(&cap), MB_OK | MB_ICONERROR);
            let _ = DestroyWindow(hwnd);
            return Ok(());
        }

        a.tray_ok = add_tray(hwnd, a.tray_icon);

        let mut msg = MSG::default();
        loop {
            let r = GetMessageW(&mut msg, None, 0, 0).0;
            if r == -1 || r == 0 {
                break;
            }
            let _ = TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }

        drop(app_box);
        let _ = CoUninitialize();
        Ok(())
    }
}

fn main() {
    let _ = run();
}
