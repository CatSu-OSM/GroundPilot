#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]

#[cfg(windows)]
mod ui;
#[cfg(windows)]
mod windows_desktop;

#[cfg(windows)]
fn main() -> eframe::Result {
    ui::launch()
}

#[cfg(not(windows))]
fn main() {
    eprintln!("The GroundPilot desktop preview currently requires Windows.");
}
