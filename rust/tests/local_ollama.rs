use groundpilot::{
    agent::{Action, App, Control, Decision, Evidence, PlanRequest, Planner, Snapshot, Window},
    ollama::Ollama,
};

fn installed_model() -> Ollama {
    Ollama::new(
        std::env::var("GROUNDPILOT_TEST_MODEL")
            .expect("Set GROUNDPILOT_TEST_MODEL to an installed local model."),
    )
    .unwrap()
}

#[tokio::test]
#[ignore = "requires local-only Ollama with a previously installed model"]
async fn plans_a_typed_launch_with_evidence() {
    let request = PlanRequest {
        objective: "Open Calculator, calculate twelve plus seven, and put the answer in a new Notepad document.",
        clarifications: &[],
        snapshot: &Snapshot::default(),
        apps: &[App::Calculator, App::Notepad].into_iter().collect(),
        interact: true,
        recent_progress: &[],
    };
    let decision = installed_model().decide(&request).await.unwrap();
    assert!(
        matches!(
            decision,
            Decision::Act {
                action: Action::Launch {
                    app: App::Calculator
                },
                expect: Evidence::WindowOpened {
                    app: App::Calculator
                },
            }
        ),
        "unexpected decision: {decision:?}"
    );
}

#[tokio::test]
#[ignore = "requires local-only Ollama with a previously installed model"]
async fn plans_a_semantic_operation_against_observed_controls() {
    let snapshot = Snapshot {
        windows: vec![Window {
            app: App::Calculator,
            title: "Calculator".into(),
            foreground: true,
            controls: vec![
                Control {
                    id: "num1Button".into(),
                    name: "One".into(),
                    value: None,
                    can_invoke: true,
                    can_write: false,
                },
                Control {
                    id: "CalculatorResults".into(),
                    name: "Display is 0".into(),
                    value: Some("0".into()),
                    can_invoke: false,
                    can_write: false,
                },
            ],
            identity: (1, 2, 3),
        }],
    };
    let request = PlanRequest {
        objective: "Press the 1 button in Calculator.",
        clarifications: &[],
        snapshot: &snapshot,
        apps: &[App::Calculator].into_iter().collect(),
        interact: true,
        recent_progress: &[],
    };
    let decision = installed_model().decide(&request).await.unwrap();
    assert!(
        matches!(
            decision,
            Decision::Act {
                action: Action::Invoke { window: 0, control: 0 },
                expect: Evidence::ControlEquals { window: 0, control: 1, ref text },
            } if text == "1"
        ),
        "unexpected decision: {decision:?}"
    );
}
