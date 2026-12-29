use schemars::JsonSchema;
use serde::{Deserialize, Serialize};
use std::collections::BTreeSet;
use std::time::Duration;
use tokio::sync::watch;

#[derive(
    Clone, Copy, Debug, Deserialize, Eq, Ord, PartialEq, PartialOrd, Serialize, JsonSchema,
)]
#[serde(rename_all = "snake_case")]
pub enum App {
    Calculator,
    Notepad,
}

#[derive(Clone)]
pub struct Grant {
    pub apps: BTreeSet<App>,
    pub interact: bool,
}

#[derive(Clone, Debug, Eq, PartialEq, Serialize)]
pub struct Control {
    pub id: String,
    pub name: String,
    pub value: Option<String>,
    pub can_invoke: bool,
    pub can_write: bool,
}

#[derive(Clone, Debug, Eq, PartialEq, Serialize)]
pub struct Window {
    pub app: App,
    pub title: String,
    pub foreground: bool,
    pub controls: Vec<Control>,
    #[serde(skip)]
    pub identity: (isize, u32, u64),
}

#[derive(Clone, Debug, Default, Eq, PartialEq, Serialize)]
pub struct Snapshot {
    pub windows: Vec<Window>,
}

impl Snapshot {
    fn window(&self, index: usize) -> Result<&Window, String> {
        self.windows
            .get(index)
            .ok_or_else(|| "That window is absent from the observation.".into())
    }
}

#[derive(Clone, Debug, Deserialize, Eq, PartialEq, JsonSchema)]
#[serde(rename_all = "snake_case", tag = "kind", deny_unknown_fields)]
pub enum Evidence {
    WindowOpened {
        app: App,
    },
    Foreground {
        window: usize,
    },
    ControlEquals {
        window: usize,
        control: usize,
        text: String,
    },
}

impl Evidence {
    fn evaluate(&self, original: &Snapshot, current: &Snapshot) -> Option<String> {
        let find_window = |index| {
            let identity = original.window(index).ok()?.identity;
            current
                .windows
                .iter()
                .find(|window| window.identity == identity)
        };
        match self {
            Self::WindowOpened { app } => {
                let mut windows = current.windows.iter().filter(|window| window.app == *app);
                let window = windows.next()?;
                windows
                    .next()
                    .is_none()
                    .then(|| format!("{} is open", window.title))
            }
            Self::Foreground { window } => {
                let window = find_window(*window)?;
                window
                    .foreground
                    .then(|| format!("{} is in the foreground", window.title))
            }
            Self::ControlEquals {
                window,
                control,
                text,
            } => {
                if text.trim().is_empty() || text.len() > 1024 {
                    return None;
                }
                let first = original.window(*window).ok()?.controls.get(*control)?;
                if first.id.is_empty() {
                    return None;
                }
                let window = find_window(*window)?;
                let mut matches = window.controls.iter().filter(|item| item.id == first.id);
                let item = matches.next()?;
                if matches.next().is_some() {
                    return None;
                }
                let actual = item.value.as_deref().unwrap_or(&item.name);
                (actual == text).then(|| format!("{} contains “{}”", window.title, text))
            }
        }
    }
}

#[derive(Clone, Debug, Deserialize, JsonSchema)]
#[serde(rename_all = "snake_case", tag = "kind", deny_unknown_fields)]
pub enum Action {
    Launch {
        app: App,
    },
    Activate {
        window: usize,
    },
    Invoke {
        window: usize,
        control: usize,
    },
    Fill {
        window: usize,
        control: usize,
        text: String,
    },
}

impl Action {
    pub fn window_index(&self) -> Option<usize> {
        match *self {
            Self::Launch { .. } => None,
            Self::Activate { window } | Self::Invoke { window, .. } | Self::Fill { window, .. } => {
                Some(window)
            }
        }
    }
}

#[derive(Clone, Debug, Deserialize, JsonSchema)]
#[serde(rename_all = "snake_case", tag = "kind", deny_unknown_fields)]
pub enum Decision {
    Act { action: Action, expect: Evidence },
    Complete { evidence: Vec<Evidence> },
    Answer { message: String },
    Clarify { question: String },
    Blocked { reason: String },
}

pub trait Desktop {
    fn observe(&mut self, grant: &Grant) -> Result<Snapshot, String>;
    fn execute(
        &mut self,
        grant: &Grant,
        snapshot: &Snapshot,
        action: &Action,
        stop: &watch::Receiver<bool>,
    ) -> Result<(), String>;
}

pub trait Planner {
    fn decide(&self, request: &PlanRequest<'_>) -> impl Future<Output = Result<Decision, String>>;
}

#[derive(Serialize)]
pub struct PlanRequest<'a> {
    pub objective: &'a str,
    pub clarifications: &'a [(String, String)],
    pub snapshot: &'a Snapshot,
    pub apps: &'a BTreeSet<App>,
    pub interact: bool,
    pub recent_progress: &'a [String],
}

#[derive(Debug)]
pub enum Event {
    Progress(String),
    Answer(String),
    Clarification(String),
    Complete(Vec<String>),
    Blocked(String),
    Stopped,
}

pub fn authorize(grant: &Grant, snapshot: &Snapshot, action: &Action) -> Result<(), String> {
    if !grant.interact {
        return Err("This task has observation access only.".into());
    }
    let app = match action {
        Action::Launch { app } => {
            if snapshot.windows.iter().any(|window| window.app == *app) {
                return Err("The application is already open. Use its observed window.".into());
            }
            *app
        }
        Action::Activate { window } => snapshot.window(*window)?.app,
        Action::Invoke { window, control } => {
            let window = snapshot.window(*window)?;
            if !window.foreground
                || !window
                    .controls
                    .get(*control)
                    .is_some_and(|item| item.can_invoke)
            {
                return Err(
                    "The control is unavailable for invocation in the active window.".into(),
                );
            }
            window.app
        }
        Action::Fill {
            window,
            control,
            text,
        } => {
            let window = snapshot.window(*window)?;
            if !window.foreground
                || !window
                    .controls
                    .get(*control)
                    .is_some_and(|item| item.can_write && item.value.as_deref() == Some(""))
                || text.trim().is_empty()
                || text.len() > 512
                || text.chars().any(|c| c.is_control() && c != '\n')
            {
                return Err(
                    "Writing requires a blank authorized editor and plain text up to 512 bytes."
                        .into(),
                );
            }
            window.app
        }
    };
    if !grant.apps.contains(&app) {
        return Err("The application is outside this task's grant.".into());
    }
    Ok(())
}

fn expectation_matches(action: &Action, expectation: &Evidence, snapshot: &Snapshot) -> bool {
    match (action, expectation) {
        (Action::Launch { app }, Evidence::WindowOpened { app: expected }) => app == expected,
        (Action::Activate { window }, Evidence::Foreground { window: expected }) => {
            window == expected
        }
        (
            Action::Invoke { window, .. },
            Evidence::ControlEquals {
                window: expected,
                control,
                ..
            },
        ) => {
            window == expected
                && snapshot.window(*window).is_ok_and(|w| {
                    w.controls
                        .get(*control)
                        .is_some_and(|item| !item.can_invoke && item.value.is_some())
                })
        }
        (
            Action::Fill {
                window,
                control,
                text,
            },
            Evidence::ControlEquals {
                window: expected_window,
                control: expected_control,
                text: expected_text,
            },
        ) => (window, control, text) == (expected_window, expected_control, expected_text),
        _ => false,
    }
}

pub async fn run(
    desktop: &mut impl Desktop,
    planner: &impl Planner,
    grant: &Grant,
    objective: &str,
    clarifications: &[(String, String)],
    mut stop: watch::Receiver<bool>,
    publish: impl Fn(Event),
) {
    let result = run_task(
        desktop,
        planner,
        grant,
        objective,
        clarifications,
        &mut stop,
        &publish,
    )
    .await;
    publish(if *stop.borrow() {
        Event::Stopped
    } else {
        result.unwrap_or_else(Event::Blocked)
    });
}

async fn run_task(
    desktop: &mut impl Desktop,
    planner: &impl Planner,
    grant: &Grant,
    objective: &str,
    clarifications: &[(String, String)],
    stop: &mut watch::Receiver<bool>,
    publish: &impl Fn(Event),
) -> Result<Event, String> {
    let mut recent_progress = Vec::new();
    let mut refusals = 0;
    for _ in 0..32 {
        if *stop.borrow() {
            return Ok(Event::Stopped);
        }
        let snapshot = desktop.observe(grant)?;
        let request = PlanRequest {
            objective,
            clarifications,
            snapshot: &snapshot,
            apps: &grant.apps,
            interact: grant.interact,
            recent_progress: &recent_progress[recent_progress.len().saturating_sub(8)..],
        };
        let inference = tokio::time::timeout(Duration::from_secs(45), planner.decide(&request));
        let decision = tokio::select! {
            biased;
            _ = stop.changed() => return Ok(Event::Stopped),
            result = inference => result.map_err(|_| "The local model timed out.")??,
        };
        match decision {
            Decision::Act { action, expect } => {
                let validation = authorize(grant, &snapshot, &action).and_then(|()| {
                    if !expectation_matches(&action, &expect, &snapshot) {
                        return Err("The action needs a specific, matching verification check.".into());
                    }
                    if expect.evaluate(&snapshot, &snapshot).is_some() {
                        return Err("The predicted outcome already holds. Observe or choose a different next step.".into());
                    }
                    Ok(())
                });
                if let Err(reason) = validation {
                    refusals += 1;
                    if refusals >= 4 {
                        return Err(reason);
                    }
                    recent_progress.push(format!("Proposal rejected. {reason}"));
                    continue;
                }
                refusals = 0;
                if *stop.borrow() {
                    return Ok(Event::Stopped);
                }
                desktop.execute(grant, &snapshot, &action, stop)?;
                publish(Event::Progress(
                    "Operation dispatched. Checking the result…".into(),
                ));
                let mut verified = None;
                for _ in 0..20 {
                    tokio::select! {
                        biased;
                        _ = stop.changed() => return Ok(Event::Stopped),
                        () = tokio::time::sleep(Duration::from_millis(150)) => {}
                    }
                    let current = desktop.observe(grant)?;
                    if let Some(description) = expect.evaluate(&snapshot, &current) {
                        verified = Some(description);
                        break;
                    }
                }
                let description = verified.ok_or("An operation was dispatched, but its expected result could not be verified. Check the application before continuing.")?;
                publish(Event::Progress(description.clone()));
                recent_progress.push(description);
            }
            Decision::Complete { evidence } => {
                if evidence.is_empty() || evidence.len() > 8 {
                    return Err(
                        "The model reported completion without a usable verification check.".into(),
                    );
                }
                let current = desktop.observe(grant)?;
                let verified = evidence
                    .iter()
                    .map(|check| check.evaluate(&snapshot, &current))
                    .collect::<Option<Vec<_>>>()
                    .ok_or("The requested outcome could not be verified in a fresh observation.")?;
                return Ok(Event::Complete(verified));
            }
            Decision::Answer { message } => return Ok(Event::Answer(message)),
            Decision::Clarify { question } => return Ok(Event::Clarification(question)),
            Decision::Blocked { reason } => return Ok(Event::Blocked(reason)),
        }
    }
    Err("The task reached the operation limit. Review the progress before continuing.".into())
}
