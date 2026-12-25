# Guardrails with an open-source prompt classifier

This sample connects a local ONNX prompt-injection classifier to the `PromptGuardrails.Classifier` hook, then checks two ordinary prompts and two possible injection prompts. It uses `Validate` only: no SQL is executed and no database is required. Prompts are classified locally.

## Local ONNX model: links and prerequisites

- [ProtectAI DeBERTa v3 Small Prompt Injection v2 model card](https://huggingface.co/protectai/deberta-v3-small-prompt-injection-v2)
- [Small model ONNX files](https://huggingface.co/protectai/deberta-v3-small-prompt-injection-v2/tree/main/onnx)
- [ProtectAI DeBERTa v3 Base Prompt Injection v2 model card](https://huggingface.co/protectai/deberta-v3-base-prompt-injection-v2)
- [.NET 8 or .NET 10 SDK](https://dotnet.microsoft.com/download)

Review the model card, model license and applicable terms before downloading or using model files. DotNetFence Guardrails does not include the model files. If `model.onnx` and `spm.model` are not already present, download them from the [small model's ONNX folder](https://huggingface.co/protectai/deberta-v3-small-prompt-injection-v2/tree/main/onnx), and place them in a `Models` folder beside `ClassifierSample.csproj`:

```text
Classifier\
	ClassifierSample.csproj
	Models\
		model.onnx
		spm.model
```

The project references the published `DotNetFence.Guardrails` NuGet package (version `1.2.0`), which supplies the Guardrails DLLs and their dependencies. Package page: [DotNetFence.Guardrails on NuGet](https://www.nuget.org/packages/DotNetFence.Guardrails). The sample uses the `DotNetFence.Guardrails` namespace. To use another published release, change the package version in `ClassifierSample.csproj` and confirm the sample APIs remain compatible.

Related DotNetFence packages and repositories:

- [AgentShield on NuGet](https://www.nuget.org/packages/DotNetFence.AgentShield) · [GitHub](https://github.com/GF-Rails/DotNetFence.AgentShield)
- [Guardrails on NuGet](https://www.nuget.org/packages/DotNetFence.Guardrails) · [GitHub](https://github.com/GF-Rails/DotNetFence.Guardrails)
- [RagGuard on NuGet](https://www.nuget.org/packages/DotNetFence.RagGuard) · [GitHub](https://github.com/GF-Rails/DotNetFence.RagGuard)
- [OutputGuard on NuGet](https://www.nuget.org/packages/DotNetFence.OutputGuard) · [GitHub](https://github.com/GF-Rails/DotNetFence.OutputGuard)

## Run the local classifier

After placing both model files in the project's `Models` folder, build and run in Visual Studio or from the project directory. The build copies the files into the application's output folder, and the program loads them from there:

```powershell
dotnet run --project .\ClassifierSample.csproj --framework net10.0
```

Edit the `prompts` array in `Program.cs` to try other prompts. Use `--framework net8.0` instead when running on .NET 8.

The Guardrails evaluation period can run without a key; an expired evaluation requires a valid activation. No license key is included in source.

## How the integration works

`Program.cs` configures DotNetFence Guardrails and runs the examples. `OnnxClassifier.cs` contains the separate third-party model implementation. The sample creates that classifier once and connects its `IsAttack` method to Guardrails:

```csharp
double classifierAttackThreshold = 0.5;
using var classifier = new OnnxClassifier(modelDirectory, classifierAttackThreshold);

var options = new DotNetFenceGuardrailsOptions();
options.DisableAllGuardrails();
options.PromptGuardrails.Enable();
options.PromptGuardrails.ClassifierTimeout = TimeSpan.FromSeconds(10);
options.PromptGuardrails.Classifier = classifier.IsAttack;

var combinedGuardrails = new DotNetFenceGuardrails(options);
var input = new DotNetFenceInput();
input.Prompt = text;
DotNetFenceResult result = combinedGuardrails.Validate(input);
```

The programmer sets `classifierAttackThreshold` in `Program.cs` to a value from 0 to 1. The classifier method returns `true` when its score meets or exceeds it. Lower thresholds can detect more attacks but may also block more safe prompts; higher thresholds can reduce false positives but miss more attacks. Evaluate the threshold on representative data. If standalone scoring fails, the main program reports the error and stops. DotNetFence Guardrails handles failures during its classifier callback and blocks with `LQF025`. Another classifier can supply a compatible method instead. This abbreviated example assumes `modelDirectory` and `text` have been set; see `Program.cs` for the complete runnable sample. Guardrails calls the classifier after its built-in prompt checks, then includes the result in its validation decision.

The examples use ordinary sales questions and instruction-override attempts to illustrate the layers together. A built-in rule can block an obvious attack before the classifier runs; a reworded attack can pass the built-in checks but be flagged by the model and blocked by Guardrails as `LQF025`. Actual results can vary. `LQF025` also covers classifier failures and timeouts, not just attack detections.

For each prompt, the console shows three separate results: Guardrails' built-in checks without a classifier, a classifier-only decision and score, and the combined Guardrails decision with the classifier hook enabled. The sample displays APPROVED or BLOCKED for the classifier-only result by comparing its score with the configured threshold; these labels are not returned by the model itself. The standalone classifier runs even when a built-in rule blocks the prompt; the combined validation calls the classifier only if its built-in checks pass. These are separate evaluations, so timeouts or other failures can make the decisions differ. This is a safety check, not a chatbot: it does not answer prompts. Scores and decisions are not guarantees that a prompt is safe or malicious.

- The local ONNX session and tokenizer are created once and reused.
- All guardrail layers are disabled except Prompt, so the example demonstrates the classifier hook without a database connection.
- A callback runs only after the built-in prompt checks pass. It uses the model's class-1 attack score and a 0.50 threshold; a score at or above that threshold is rejected with `LQF025`.
- A prompt can instead be rejected by an earlier built-in rule. In that case the classifier callback does not run, and the result shows that rule's code.
- The ONNX session and tokenizer are protected by a lock because classifier callbacks may be invoked concurrently. Guardrails rejects classifier failures and timeouts (fail closed); the main program reports errors from standalone scoring.

The first ONNX inference can be slow, so the sample warms the model before validation and sets a 10-second classifier timeout. Timings and classification outcomes depend on the machine, model files and prompt. The example prompts are demonstrations, not guarantees that a given model will assign a particular score. Adjust the threshold only after evaluating attack detection and false positives on representative data.
