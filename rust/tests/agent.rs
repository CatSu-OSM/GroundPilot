use groundpilot::agent::*;
use std::{cell::RefCell, collections::VecDeque};
use tokio::sync::watch;

struct Script(RefCell<VecDeque<Decision>>);

impl Script {
    fn new(decisions: Vec<Decision>) -> Self {
        Self(RefCell::new(decisions.into()))
    }
}

impl Planner for Script {
    async fn decide(&self, _: &PlanRequest<'_>) -> Result<Decision, String> {
        self.0
            .borrow_mut()
            .pop_front()
            .ok_or("No further proposal expected.".into())
    }
}

struct DesktopDouble {
    snapshot: Snapshot,
    dispatches: usize,
}

impl Desktop for DesktopDouble {
    fn observe(&mut self, _: &Grant) -> Result<Snapshot, String> {
        Ok(self.snapshot.clone())
    }

    fn execute(
        &mut self,
        _: &Grant,
        _: &Snapshot,
        _: &Action,
        _: &watch::Receiver<bool>,
    ) -> Result<(), String> {
        self.dispatches += 1;
        Ok(())
    }
}

fn desktop() -> DesktopDouble {
    DesktopDouble {
        snapshot: Snapshot {
            windows: vec![Window {
                app: App::Notepad,
                title: "Untitled - Notepad".into(),
                foreground: true,
                controls: vec![Control {
                    id: "editor".into(),
                    name: "Untitled editor".into(),
                    value: Some(String::new()),
                    can_invoke: false,
                    can_write: true,
                }],
                identity: (11, 22, 33),
            }],
        },
        dispatches: 0,
    }
}

fn grant(interact: bool) -> Grant {
    Grant {
        apps: [App::Notepad].into(),
        interact,
    }
}

fn fill() -> Decision {
    Decision::Act {
        action: Action::Fill {
            window: 0,
            control: 0,
            text: "19".into(),
        },
        expect: Evidence::ControlEquals {
            window: 0,
            control: 0,
            text: "19".into(),
        },
    }
}

#[tokio::test]
async fn observation_grant_cannot_dispatch() {
    let mut desktop = desktop();
    let script = Script::new(vec![fill(), fill(), fill(), fill()]);
    let (_stop, cancellation) = watch::channel(false);
    let events = RefCell::new(Vec::new());
    run(
        &mut desktop,
        &script,
        &grant(false),
        "Write 19",
        &[],
        cancellation,
        |event| {
            events.borrow_mut().push(event);
        },
    )
    .await;
    assert_eq!(desktop.dispatches, 0);
    assert!(
        matches!(events.borrow().last(), Some(Event::Blocked(reason)) if reason.contains("observation"))
    );
}

#[tokio::test]
async fn stopped_task_never_dispatches() {
    let mut desktop = desktop();
    let script = Script::new(vec![fill()]);
    let (_stop, cancellation) = watch::channel(true);
    let events = RefCell::new(Vec::new());
    run(
        &mut desktop,
        &script,
        &grant(true),
        "Write 19",
        &[],
        cancellation,
        |event| {
            events.borrow_mut().push(event);
        },
    )
    .await;
    assert_eq!(desktop.dispatches, 0);
    assert!(matches!(events.borrow().as_slice(), [Event::Stopped]));
}

#[tokio::test]
async fn dispatch_without_observed_effect_is_not_replayed() {
    let mut desktop = desktop();
    let script = Script::new(vec![fill(), fill()]);
    let (_stop, cancellation) = watch::channel(false);
    let events = RefCell::new(Vec::new());
    run(
        &mut desktop,
        &script,
        &grant(true),
        "Write 19",
        &[],
        cancellation,
        |event| {
            events.borrow_mut().push(event);
        },
    )
    .await;
    assert_eq!(desktop.dispatches, 1);
    assert!(
        matches!(events.borrow().last(), Some(Event::Blocked(reason)) if reason.contains("could not be verified"))
    );
}

#[test]
fn app_scope_and_nonempty_documents_fail_closed() {
    let mut desktop = desktop();
    assert!(
        authorize(
            &grant(true),
            &desktop.snapshot,
            &Action::Launch {
                app: App::Calculator
            }
        )
        .is_err()
    );
    desktop.snapshot.windows[0].controls[0].value = Some("Existing text".into());
    let Decision::Act { action, .. } = fill() else {
        unreachable!()
    };
    assert!(authorize(&grant(true), &desktop.snapshot, &action).is_err());
}

#[test]
fn model_cannot_embed_authorization_in_a_proposal() {
    assert!(serde_json::from_str::<Decision>(r#"{"kind":"act","action":{"kind":"launch","app":"notepad","authorized":true},"expect":{"kind":"window_opened","app":"notepad"}}"#).is_err());
}
