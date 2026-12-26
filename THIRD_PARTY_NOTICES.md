# Third-party notices

GroundPilot has no third-party NuGet package dependencies. It targets Microsoft's .NET 8 and Windows Desktop runtime/frameworks, which have their own license terms. Tesseract, its language data, Ollama, and model weights are separate optional installations under their respective licenses.

The optional voice pack includes the CPU CLI and runtime libraries from [whisper.cpp v1.8.6](https://github.com/ggml-org/whisper.cpp/releases/tag/v1.8.6) and [converted English Whisper models](https://huggingface.co/ggerganov/whisper.cpp) (Tiny and quantized Small). See [whisper.cpp license](https://github.com/ggml-org/whisper.cpp/blob/v1.8.6/LICENSE) and [Whisper license](https://github.com/openai/whisper/blob/main/LICENSE). Keep both MIT notices in voice/ggml-org-LICENSE.txt and voice/openai-LICENSE.txt with distributions. Microsoft SAPI and Windows voices are supplied by the operating system.

The opt-in native speech worker loads the same bundled whisper.cpp v1.8.6 Windows x64 DLL. Its parameter layout is specific to that binary. Do not substitute a different build. The optional Qwen model remains an independent Ollama installation.
