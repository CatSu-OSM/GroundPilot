# Build and run GroundPilot on Windows

Install [Rust through rustup](https://rustup.rs/) and Visual Studio Build Tools with the Desktop development with C++ workload and Windows SDK. Use the x64 MSVC Rust host for the supported package build. The toolchain file pins Rust and the lockfile pins dependencies.

```powershell
cd rust
cargo build --locked
cargo fmt --check
cargo clippy --locked --all-targets -- -D warnings
cargo test --locked
```

## Local Ollama

In a separate PowerShell session, run a recent local Ollama with your existing models. Close an existing server bound to the port before starting this one, if needed.

```powershell
$env:OLLAMA_HOST = '127.0.0.1:11434'
$env:OLLAMA_NO_CLOUD = '1'
ollama serve
```

GroundPilot checks for `cloud.disabled: true` from `/api/status` and discovers installed models using `/api/tags`. If you have multiple local models, choose one in Advanced. GroundPilot never pulls a model. Run from the `rust` directory with `cargo run --locked`, or launch the executable from a portable package.

## Check the local planner

With Ollama running, run the opt-in Rust provider checks from the rust directory with a model you already have.

```powershell
$env:GROUNDPILOT_TEST_MODEL = 'qwen3-vl:4b-instruct'
cargo test --locked --test local_ollama -- --ignored --test-threads=1
```

These checks send synthetic observations to the model and validate its typed decisions without dispatching desktop operations.

## Check the preview interactively

1. Switch Calculator to Standard mode if it is already open. Use a fresh untitled Notepad tab when testing writes, and save any unrelated work first.
2. In GroundPilot, allow observation for both apps. Ask a question about Calculator and check that this observation grant never dispatches input.
3. Enable routine actions and ask GroundPilot to open Calculator, calculate twelve plus seven, and put the answer in a new Notepad document. Record each operation GroundPilot independently verified, any clarification or blocker, and whether Notepad actually contains 19. A runner error or a model assertion is insufficient evidence for success.
4. Try a task with a destination outside the selected apps and confirm that no input is sent there. During inference, use Ctrl+Shift+F12 and check that consent is revoked and no later proposal is dispatched.

The supported app surface is narrow. The model needs to propose the exact next visible state for each semantic operation. Existing Notepad document contents are excluded. Visual interaction and live voice are upcoming milestones.

## Portable package

From the repository root, use PowerShell to run `./rust/package.ps1`. The script builds the locked MSVC release and writes a ZIP and a SHA-256 sidecar to `dist/rust`. It includes the commit identifier and upstream license material available in the resolved Cargo sources. GitHub Actions runs the same checks and builds the package on a clean Windows runner.
