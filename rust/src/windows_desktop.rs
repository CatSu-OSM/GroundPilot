use groundpilot::agent::{Action, App, Control, Desktop, Grant, Snapshot, Window, authorize};
use std::{path::PathBuf, process::Command};
use tokio::sync::watch;
use windows::{
    Win32::{
        Foundation::{CloseHandle, FILETIME, HWND, LPARAM},
        System::{
            Com::{
                CLSCTX_INPROC_SERVER, COINIT_MULTITHREADED, CoCreateInstance, CoInitializeEx,
                CoUninitialize,
            },
            SystemInformation::GetSystemDirectoryW,
            Threading::{
                GetProcessTimes, OpenProcess, PROCESS_NAME_WIN32,
                PROCESS_QUERY_LIMITED_INFORMATION, QueryFullProcessImageNameW,
            },
        },
        UI::{
            Accessibility::*,
            Input::KeyboardAndMouse::{GetLastInputInfo, LASTINPUTINFO},
            WindowsAndMessaging::{
                EnumChildWindows, EnumWindows, GetForegroundWindow, GetWindowTextW,
                GetWindowThreadProcessId, IsWindowVisible, SetForegroundWindow,
            },
        },
    },
    core::{BOOL, BSTR, PWSTR},
};

pub struct WindowsDesktop {
    automation: Option<IUIAutomation>,
    system: PathBuf,
    packages: PathBuf,
    input_stamp: u32,
    written: Option<((isize, u32, u64), String)>,
}

impl Drop for WindowsDesktop {
    fn drop(&mut self) {
        drop(self.automation.take());
        unsafe { CoUninitialize() };
    }
}

impl WindowsDesktop {
    pub fn new() -> Result<Self, String> {
        let mut path = [0; 512];
        let length = unsafe { GetSystemDirectoryW(Some(&mut path)) } as usize;
        if length == 0 || length >= path.len() {
            return Err("Windows system directory is unavailable.".into());
        }
        let system = PathBuf::from(String::from_utf16_lossy(&path[..length]));
        let packages = system
            .ancestors()
            .nth(2)
            .ok_or("Windows volume is unavailable.")?
            .join("Program Files")
            .join("WindowsApps");
        unsafe { CoInitializeEx(None, COINIT_MULTITHREADED).ok() }.map_err(native_error)?;
        match unsafe { CoCreateInstance(&CUIAutomation, None, CLSCTX_INPROC_SERVER) } {
            Ok(automation) => Ok(Self {
                automation: Some(automation),
                system,
                packages,
                input_stamp: 0,
                written: None,
            }),
            Err(error) => {
                unsafe { CoUninitialize() };
                Err(native_error(error))
            }
        }
    }

    fn process(&self, hwnd: HWND) -> Option<(App, u32, u64)> {
        let mut pid = 0;
        unsafe { GetWindowThreadProcessId(hwnd, Some(&mut pid)) };
        if pid == 0 {
            return None;
        }
        let handle = unsafe { OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid) }.ok()?;
        let mut path = [0; 2048];
        let mut size = path.len() as u32;
        let mut creation = FILETIME::default();
        let mut exit = FILETIME::default();
        let mut kernel = FILETIME::default();
        let mut user = FILETIME::default();
        let image = unsafe {
            QueryFullProcessImageNameW(
                handle,
                PROCESS_NAME_WIN32,
                PWSTR(path.as_mut_ptr()),
                &mut size,
            )
        };
        let times =
            unsafe { GetProcessTimes(handle, &mut creation, &mut exit, &mut kernel, &mut user) };
        let _ = unsafe { CloseHandle(handle) };
        image.ok()?;
        times.ok()?;
        let path = String::from_utf16_lossy(&path[..size as usize]).to_ascii_lowercase();
        let notepad = self
            .system
            .join("notepad.exe")
            .to_string_lossy()
            .to_ascii_lowercase();
        let package_root = self.packages.to_string_lossy().to_ascii_lowercase();
        let app = if path == notepad {
            App::Notepad
        } else {
            let within = path.strip_prefix(&package_root)?.strip_prefix('\\')?;
            let (package, executable) = within.split_once('\\')?;
            if !package.ends_with("__8wekyb3d8bbwe") {
                return None;
            }
            match executable {
                "calculatorapp.exe" if package.starts_with("microsoft.windowscalculator_") => {
                    App::Calculator
                }
                "notepad.exe" | "notepad\\notepad.exe"
                    if package.starts_with("microsoft.windowsnotepad_") =>
                {
                    App::Notepad
                }
                _ => return None,
            }
        };
        Some((
            app,
            pid,
            (u64::from(creation.dwHighDateTime) << 32) | u64::from(creation.dwLowDateTime),
        ))
    }

    fn identify(&self, hwnd: HWND) -> Option<(HWND, App, u32, u64)> {
        if let Some((app, pid, created)) = self.process(hwnd) {
            return Some((hwnd, app, pid, created));
        }
        let mut children = Vec::new();
        let _ = unsafe {
            EnumChildWindows(
                Some(hwnd),
                Some(collect),
                LPARAM(&mut children as *mut Vec<HWND> as isize),
            )
        };
        let mut matches = children.into_iter().filter_map(|child| {
            let (app, pid, created) = self.process(child)?;
            Some((child, app, pid, created))
        });
        let first = matches.next()?;
        matches
            .all(|child| child.2 == first.2 && child.3 == first.3)
            .then_some(first)
    }

    fn inspect(&self, hwnd: HWND, grant: &Grant) -> Option<(Window, Vec<IUIAutomationElement>)> {
        let (provider, app, pid, created) = self.identify(hwnd)?;
        if !grant.apps.contains(&app) {
            return None;
        }
        let foreground = unsafe { GetForegroundWindow() } == hwnd;
        let mut title = [0; 256];
        let length = unsafe { GetWindowTextW(hwnd, &mut title) } as usize;
        if length == 0 {
            return None;
        }
        let title = String::from_utf16_lossy(&title[..length]);
        let untitled = title == "Untitled - Notepad" || title == "*Untitled - Notepad";
        let identity = (hwnd.0 as isize, pid, created);
        let written = self
            .written
            .as_ref()
            .filter(|(previous, _)| *previous == identity)
            .map(|(_, text)| text.as_str());
        let mut window = Window {
            app,
            title: match app {
                App::Calculator => "Calculator",
                App::Notepad if untitled => "Untitled - Notepad",
                App::Notepad => "Notepad (existing document)",
            }
            .into(),
            foreground,
            controls: Vec::new(),
            identity,
        };
        let mut elements = Vec::new();
        if app == App::Notepad && !untitled {
            return Some((window, elements));
        }
        let automation = self.automation.as_ref()?;
        let root = unsafe { automation.ElementFromHandle(provider) }.ok()?;
        let walker = unsafe { automation.ControlViewWalker() }.ok()?;
        let mut pending = vec![(root, 0)];
        let mut count = 0;
        while let Some((element, depth)) = pending.pop() {
            count += 1;
            if count > 350 {
                break;
            }
            unsafe {
                if depth > 0
                    && let Ok(sibling) = walker.GetNextSiblingElement(&element)
                {
                    pending.push((sibling, depth));
                }
                if depth < 18
                    && let Ok(child) = walker.GetFirstChildElement(&element)
                {
                    pending.push((child, depth + 1));
                }
                if element.CurrentProcessId().ok() != Some(pid as i32)
                    || !element
                        .CurrentIsPassword()
                        .is_ok_and(|value| !value.as_bool())
                    || !element
                        .CurrentIsOffscreen()
                        .is_ok_and(|value| !value.as_bool())
                {
                    continue;
                }
                if let Some(control) = inspect_control(&element, app, written) {
                    window.controls.push(control);
                    elements.push(element);
                }
            }
        }
        Some((window, elements))
    }
}

unsafe extern "system" fn collect(hwnd: HWND, context: LPARAM) -> BOOL {
    if unsafe { IsWindowVisible(hwnd) }.as_bool() {
        unsafe { &mut *(context.0 as *mut Vec<HWND>) }.push(hwnd);
    }
    true.into()
}

fn calculator_button(id: &str) -> bool {
    matches!(
        id,
        "plusButton"
            | "minusButton"
            | "multiplyButton"
            | "divideButton"
            | "equalButton"
            | "decimalSeparatorButton"
            | "clearButton"
            | "negateButton"
            | "backSpaceButton"
            | "squareRootButton"
            | "xpower2Button"
    ) || (id.len() == 10
        && id.starts_with("num")
        && id.as_bytes()[3].is_ascii_digit()
        && id.ends_with("Button"))
}

fn inspect_control(
    element: &IUIAutomationElement,
    app: App,
    written: Option<&str>,
) -> Option<Control> {
    unsafe {
        let id = element.CurrentAutomationId().ok()?.to_string();
        let kind = element.CurrentControlType().ok()?;
        let enabled = element
            .CurrentIsEnabled()
            .is_ok_and(|value| value.as_bool());
        match app {
            App::Calculator if kind == UIA_ButtonControlTypeId && calculator_button(&id) => {
                let name = element.CurrentName().ok()?.to_string();
                Some(Control {
                    id,
                    name,
                    value: None,
                    can_invoke: enabled,
                    can_write: false,
                })
            }
            App::Calculator
                if matches!(id.as_str(), "CalculatorResults" | "CalculatorExpression") =>
            {
                let name = element.CurrentName().ok()?.to_string();
                let value = if id == "CalculatorResults" {
                    name.strip_prefix("Display is ")
                        .unwrap_or(&name)
                        .trim()
                        .to_string()
                } else {
                    name.trim().to_string()
                };
                Some(Control {
                    id,
                    name,
                    value: Some(value),
                    can_invoke: false,
                    can_write: false,
                })
            }
            App::Notepad if kind == UIA_DocumentControlTypeId || kind == UIA_EditControlTypeId => {
                let pattern = element
                    .GetCurrentPatternAs::<IUIAutomationValuePattern>(UIA_ValuePatternId)
                    .ok()?;
                let value = pattern.CurrentValue().ok()?.to_string();
                let can_write = enabled
                    && value.is_empty()
                    && pattern
                        .CurrentIsReadOnly()
                        .is_ok_and(|read_only| !read_only.as_bool());
                let value = (value.is_empty() || written == Some(&value)).then_some(value);
                let id = if id.is_empty() {
                    "untitled-editor".into()
                } else {
                    id
                };
                Some(Control {
                    id,
                    name: "Untitled editor".into(),
                    value,
                    can_invoke: false,
                    can_write,
                })
            }
            _ => None,
        }
    }
}

pub fn input_stamp() -> Result<u32, String> {
    let mut info = LASTINPUTINFO {
        cbSize: size_of::<LASTINPUTINFO>() as u32,
        dwTime: 0,
    };
    unsafe { GetLastInputInfo(&mut info) }
        .ok()
        .map_err(native_error)?;
    Ok(info.dwTime)
}

fn native_error(error: windows::core::Error) -> String {
    format!("Windows desktop operation failed. {error}")
}

impl Desktop for WindowsDesktop {
    fn observe(&mut self, grant: &Grant) -> Result<Snapshot, String> {
        self.input_stamp = input_stamp()?;
        let mut handles = Vec::new();
        unsafe {
            EnumWindows(
                Some(collect),
                LPARAM(&mut handles as *mut Vec<HWND> as isize),
            )
        }
        .map_err(native_error)?;
        let mut windows = handles
            .into_iter()
            .filter_map(|hwnd| self.inspect(hwnd, grant).map(|(window, _)| window))
            .collect::<Vec<_>>();
        windows.sort_by_key(|window| (window.app, window.identity));
        Ok(Snapshot { windows })
    }

    fn execute(
        &mut self,
        grant: &Grant,
        snapshot: &Snapshot,
        action: &Action,
        stop: &watch::Receiver<bool>,
    ) -> Result<(), String> {
        authorize(grant, snapshot, action)?;
        let stamp = self.input_stamp;
        let preflight = || -> Result<(), String> {
            if *stop.borrow() || input_stamp()? != stamp {
                return Err("Input changed while planning. Desktop operation canceled.".into());
            }
            Ok(())
        };
        preflight()?;
        if let Action::Launch { app } = action {
            let mut handles = Vec::new();
            unsafe {
                EnumWindows(
                    Some(collect),
                    LPARAM(&mut handles as *mut Vec<HWND> as isize),
                )
            }
            .map_err(native_error)?;
            if handles.into_iter().any(|hwnd| {
                self.identify(hwnd)
                    .is_some_and(|(_, found, _, _)| found == *app)
            }) {
                return Err(
                    "The target application appeared while planning. Start a fresh observation."
                        .into(),
                );
            }
            preflight()?;
            let executable = match app {
                App::Calculator => "calc.exe",
                App::Notepad => "notepad.exe",
            };
            return Command::new(self.system.join(executable))
                .spawn()
                .map(|_| ())
                .map_err(|error| format!("Application launch failed. {error}"));
        }
        let observed = &snapshot.windows[action.window_index().ok_or("Missing target window.")?];
        let hwnd = HWND(observed.identity.0 as *mut _);
        let (current, elements) = self
            .inspect(hwnd, grant)
            .ok_or("The observed target window closed.")?;
        if current != *observed {
            return Err("The target changed while planning. No action was sent.".into());
        }
        preflight()?;
        if matches!(action, Action::Activate { .. }) {
            return unsafe { SetForegroundWindow(hwnd) }
                .ok()
                .map_err(native_error);
        }
        if unsafe { GetForegroundWindow() } != hwnd {
            return Err("The authorized target lost focus.".into());
        }
        match action {
            Action::Invoke { control, .. } => {
                let pattern = unsafe {
                    elements[*control]
                        .GetCurrentPatternAs::<IUIAutomationInvokePattern>(UIA_InvokePatternId)
                }
                .map_err(native_error)?;
                preflight()?;
                if unsafe { GetForegroundWindow() } != hwnd {
                    return Err("The authorized target lost focus.".into());
                }
                unsafe { pattern.Invoke() }.map_err(native_error)
            }
            Action::Fill { control, text, .. } => {
                let pattern = unsafe {
                    elements[*control]
                        .GetCurrentPatternAs::<IUIAutomationValuePattern>(UIA_ValuePatternId)
                }
                .map_err(native_error)?;
                if !unsafe { pattern.CurrentValue() }
                    .map_err(native_error)?
                    .is_empty()
                {
                    return Err("The editor is no longer blank.".into());
                }
                preflight()?;
                if unsafe { GetForegroundWindow() } != hwnd {
                    return Err("The authorized target lost focus.".into());
                }
                unsafe { pattern.SetValue(&BSTR::from(text.as_str())) }.map_err(native_error)?;
                self.written = Some((current.identity, text.clone()));
                Ok(())
            }
            _ => unreachable!(),
        }
    }
}
