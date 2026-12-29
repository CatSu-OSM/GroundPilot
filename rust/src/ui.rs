use crate::windows_desktop::WindowsDesktop;
use eframe::egui::{self, Color32, FontId, RichText};
use groundpilot::{
    agent::{self, App, Event, Grant},
    ollama::Ollama,
};
use std::{
    sync::{
        Arc, Mutex,
        mpsc::{self, Receiver, Sender},
    },
    thread,
    time::Duration,
};
use tokio::sync::watch;
use windows::Win32::UI::{
    Input::KeyboardAndMouse::{
        MOD_CONTROL, MOD_NOREPEAT, MOD_SHIFT, RegisterHotKey, UnregisterHotKey, VK_F12,
    },
    WindowsAndMessaging::{MSG, PM_REMOVE, PeekMessageW, WM_HOTKEY},
};

const ACCENT: Color32 = Color32::from_rgb(132, 226, 191);

enum Update {
    Task(Event),
    Models(Result<Vec<String>, String>),
    Hotkey(Result<(), String>),
    EmergencyStop,
}

#[derive(Default)]
struct Objective {
    text: String,
    clarifications: Vec<(String, String)>,
}

struct GroundPilot {
    sender: Sender<Update>,
    receiver: Receiver<Update>,
    stop: Arc<Mutex<Option<watch::Sender<bool>>>>,
    objective: Objective,
    question: Option<String>,
    history: Vec<(bool, String)>,
    progress: String,
    entry: String,
    models: Vec<String>,
    model: String,
    observe: bool,
    interact: bool,
    calculator: bool,
    notepad: bool,
    running: bool,
    discovering: bool,
    hotkey: bool,
    model_status: String,
}

pub fn launch() -> eframe::Result {
    eframe::run_native(
        "GroundPilot",
        eframe::NativeOptions {
            viewport: egui::ViewportBuilder::default()
                .with_inner_size([650.0, 690.0])
                .with_min_inner_size([415.0, 470.0]),
            ..Default::default()
        },
        Box::new(|cc| Ok(Box::new(GroundPilot::new(&cc.egui_ctx)))),
    )
}

fn emergency_stop(
    stop: Arc<Mutex<Option<watch::Sender<bool>>>>,
    updates: Sender<Update>,
    context: egui::Context,
) {
    thread::spawn(move || {
        let registration = unsafe { RegisterHotKey(None, 1, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, u32::from(VK_F12.0)) }
            .map_err(|_| "Ctrl+Shift+F12 is unavailable. Close the app using that shortcut and reopen GroundPilot.".into());
        let registered = registration.is_ok();
        let _ = updates.send(Update::Hotkey(registration));
        context.request_repaint();
        if !registered {
            return;
        }
        loop {
            if Arc::strong_count(&stop) == 1 {
                break;
            }
            let mut message = MSG::default();
            if unsafe { PeekMessageW(&mut message, None, WM_HOTKEY, WM_HOTKEY, PM_REMOVE) }
                .as_bool()
            {
                if let Ok(active) = stop.lock()
                    && let Some(sender) = &*active
                {
                    sender.send_replace(true);
                }
                let _ = updates.send(Update::EmergencyStop);
                context.request_repaint();
            }
            thread::sleep(Duration::from_millis(20));
        }
        let _ = unsafe { UnregisterHotKey(None, 1) };
    });
}

impl GroundPilot {
    fn new(context: &egui::Context) -> Self {
        let mut style = (*context.style()).clone();
        style.visuals = egui::Visuals::dark();
        style.visuals.panel_fill = Color32::from_rgb(20, 26, 29);
        style.visuals.selection.bg_fill = Color32::from_rgb(35, 90, 77);
        style.spacing.item_spacing = egui::vec2(10.0, 9.0);
        context.set_style(style);
        let (sender, receiver) = mpsc::channel();
        let stop = Arc::new(Mutex::new(None));
        emergency_stop(stop.clone(), sender.clone(), context.clone());
        let mut app = Self {
            sender,
            receiver,
            stop,
            objective: Objective::default(),
            question: None,
            history: Vec::new(),
            progress: "Ready".into(),
            entry: String::new(),
            models: Vec::new(),
            model: String::new(),
            observe: false,
            interact: false,
            calculator: true,
            notepad: true,
            running: false,
            discovering: false,
            hotkey: false,
            model_status: String::new(),
        };
        app.discover(context);
        app
    }

    fn discover(&mut self, context: &egui::Context) {
        self.discovering = true;
        self.model_status = "Checking local Ollama…".into();
        let sender = self.sender.clone();
        let context = context.clone();
        thread::spawn(move || {
            let models = runtime().and_then(|runtime| {
                let provider = Ollama::new(String::new())?;
                runtime.block_on(async {
                    tokio::time::timeout(Duration::from_secs(8), provider.models())
                        .await
                        .map_err(|_| "Ollama model discovery timed out.".to_string())?
                })
            });
            let _ = sender.send(Update::Models(models));
            context.request_repaint();
        });
    }

    fn submit(&mut self, context: &egui::Context) {
        let input = self.entry.trim();
        if input.is_empty()
            || input.len() > 4000
            || self.running
            || self.model.is_empty()
            || !self.observe
        {
            return;
        }
        let input = std::mem::take(&mut self.entry).trim().to_owned();
        if let Some(question) = self.question.take() {
            self.objective
                .clarifications
                .push((question, input.clone()));
        } else {
            self.objective = Objective {
                text: input.clone(),
                clarifications: Vec::new(),
            };
        }
        self.history.push((true, input));
        let (stop_sender, stop_receiver) = watch::channel(false);
        *self.stop.lock().expect("Stop lock poisoned") = Some(stop_sender);
        self.running = true;
        self.progress = "Observing and planning…".into();
        let grant = Grant {
            apps: [
                (App::Calculator, self.calculator),
                (App::Notepad, self.notepad),
            ]
            .into_iter()
            .filter_map(|(app, allow)| allow.then_some(app))
            .collect(),
            interact: self.interact && self.hotkey,
        };
        let model = self.model.clone();
        let Objective {
            text,
            clarifications,
        } = std::mem::take(&mut self.objective);
        self.objective = Objective {
            text: text.clone(),
            clarifications: clarifications.clone(),
        };
        let sender = self.sender.clone();
        let context = context.clone();
        thread::spawn(move || {
            let publish = |event| {
                let _ = sender.send(Update::Task(event));
                context.request_repaint();
            };
            let run = || -> Result<(), String> {
                let runtime = runtime()?;
                let provider = Ollama::new(model)?;
                let mut desktop = WindowsDesktop::new()?;
                runtime.block_on(agent::run(
                    &mut desktop,
                    &provider,
                    &grant,
                    &text,
                    &clarifications,
                    stop_receiver,
                    publish,
                ));
                Ok(())
            };
            if let Err(error) = run() {
                publish(Event::Blocked(error));
            }
        });
    }

    fn stop(&mut self) {
        if let Ok(active) = self.stop.lock()
            && let Some(sender) = &*active
        {
            sender.send_replace(true);
            self.progress = "Stopping…".into();
        }
        self.observe = false;
        self.interact = false;
        self.question = None;
    }

    fn drain(&mut self) {
        while let Ok(message) = self.receiver.try_recv() {
            match message {
                Update::Models(result) => {
                    self.discovering = false;
                    match result {
                        Ok(models) => {
                            if !models.contains(&self.model) {
                                self.model = models.first().cloned().unwrap_or_default();
                            }
                            self.model_status = if models.is_empty() {
                                "Ollama has no installed local models.".into()
                            } else {
                                format!("{} available locally", models.len())
                            };
                            self.models = models;
                        }
                        Err(error) => {
                            self.models.clear();
                            self.model.clear();
                            self.model_status = error;
                        }
                    }
                }
                Update::EmergencyStop => self.stop(),
                Update::Hotkey(result) => match result {
                    Ok(()) => self.hotkey = true,
                    Err(error) => self.history.push((false, error)),
                },
                Update::Task(Event::Progress(progress)) => {
                    self.progress = progress;
                }
                Update::Task(event) => {
                    self.running = false;
                    *self.stop.lock().expect("Stop lock poisoned") = None;
                    let (status, reply) = match event {
                        Event::Answer(reply) => ("Ready", reply),
                        Event::Clarification(question) => {
                            self.question = Some(question.clone());
                            ("Waiting for your answer", question)
                        }
                        Event::Complete(checks) => ("Verified", checks.join("\n")),
                        Event::Blocked(reason) => ("Blocked", reason),
                        Event::Stopped => {
                            self.observe = false;
                            self.interact = false;
                            self.question = None;
                            ("Stopped", "Desktop access revoked. Check the target application before continuing.".into())
                        }
                        Event::Progress(_) => unreachable!(),
                    };
                    self.progress = status.into();
                    self.history.push((false, reply));
                }
            }
        }
    }
}

impl Drop for GroundPilot {
    fn drop(&mut self) {
        self.stop();
    }
}

impl eframe::App for GroundPilot {
    fn update(&mut self, context: &egui::Context, _frame: &mut eframe::Frame) {
        self.drain();
        egui::TopBottomPanel::top("header").show(context, |ui| {
            ui.add_space(8.0);
            ui.horizontal(|ui| {
                ui.label(
                    RichText::new("GroundPilot")
                        .font(FontId::proportional(27.0))
                        .color(ACCENT),
                );
                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    if ui
                        .add_enabled(
                            self.running || self.observe,
                            egui::Button::new("Stop and revoke"),
                        )
                        .clicked()
                    {
                        self.stop();
                    }
                });
            });
            ui.add_space(4.0);
        });
        egui::TopBottomPanel::bottom("composer").show(context, |ui| {
            ui.add_space(6.0);
            ui.label(RichText::new(&self.progress).color(ACCENT));
            let hint = if self.question.is_some() {
                "Answer GroundPilot’s question"
            } else {
                "Ask a question or describe a task"
            };
            ui.add_enabled(
                !self.running,
                egui::TextEdit::multiline(&mut self.entry)
                    .desired_width(f32::INFINITY)
                    .desired_rows(2)
                    .hint_text(hint),
            );
            ui.horizontal(|ui| {
                let ready = !self.running
                    && !self.model.is_empty()
                    && self.observe
                    && !self.entry.trim().is_empty()
                    && self.entry.trim().len() <= 4000
                    && (self.calculator || self.notepad);
                if ui
                    .add_enabled(
                        ready,
                        egui::Button::new(if self.question.is_some() {
                            "Continue"
                        } else {
                            "Send"
                        }),
                    )
                    .clicked()
                {
                    self.submit(context);
                }
                if self.hotkey {
                    ui.label("Emergency stop  Ctrl+Shift+F12");
                }
            });
            ui.add_space(5.0);
        });
        egui::CentralPanel::default().show(context, |ui| {
            egui::CollapsingHeader::new("Desktop access")
                .default_open(true)
                .show(ui, |ui| {
                    ui.add_enabled_ui(!self.running, |ui| {
                        ui.horizontal(|ui| {
                            ui.checkbox(&mut self.calculator, "Calculator");
                            ui.checkbox(&mut self.notepad, "Notepad");
                        });
                        if ui
                            .checkbox(&mut self.observe, "Allow observation of selected apps")
                            .changed()
                            && !self.observe
                        {
                            self.interact = false;
                        }
                        ui.add_enabled(
                            self.observe && self.hotkey,
                            egui::Checkbox::new(
                                &mut self.interact,
                                "Allow routine actions in selected apps",
                            ),
                        );
                    });
                });
            egui::CollapsingHeader::new("Advanced")
                .default_open(self.model.is_empty())
                .show(ui, |ui| {
                    ui.label(&self.model_status);
                    ui.add_enabled_ui(!self.running && !self.discovering, |ui| {
                        if ui.button("Find installed models").clicked() {
                            self.discover(context);
                        }
                        egui::ComboBox::from_label("Local model")
                            .selected_text(if self.model.is_empty() {
                                "Select a model"
                            } else {
                                &self.model
                            })
                            .show_ui(ui, |ui| {
                                for model in &self.models {
                                    ui.selectable_value(&mut self.model, model.clone(), model);
                                }
                            });
                    });
                });
            ui.separator();
            egui::ScrollArea::vertical()
                .stick_to_bottom(true)
                .show(ui, |ui| {
                    for (user, text) in &self.history {
                        ui.label(
                            RichText::new(if *user { "You" } else { "GroundPilot" })
                                .strong()
                                .color(ACCENT),
                        );
                        ui.label(text);
                        ui.add_space(6.0);
                    }
                });
        });
    }
}

fn runtime() -> Result<tokio::runtime::Runtime, String> {
    tokio::runtime::Builder::new_current_thread()
        .enable_all()
        .build()
        .map_err(|error| error.to_string())
}
