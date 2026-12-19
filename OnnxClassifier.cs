// DataFenceComponents.com Classifier Example
// Template based on the ONNX classifier example in the DataFence Guardrails API documentation.
// This model-specific adapter loads the ProtectAI model and exposes IsAttack for the Guardrails classifier hook.
// It is application code, not part of the DataFence Guardrails API; other models may need a different adapter.
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

sealed class OnnxClassifier : IDisposable
{
    private readonly InferenceSession _session;
    private readonly SentencePieceTokenizer _tokenizer;
    private readonly string[] _inputNames;
    private readonly object _sync = new();
    private readonly double _attackThreshold;

    public double AttackThreshold => _attackThreshold;

    public OnnxClassifier(string modelDirectory, double classifierAttackThreshold = 0.5)
    {
        _attackThreshold = classifierAttackThreshold;
        _session = new InferenceSession(Path.Combine(modelDirectory, "model.onnx"));
        using FileStream tokenizerFile = File.OpenRead(Path.Combine(modelDirectory, "spm.model"));
        _tokenizer = SentencePieceTokenizer.Create(tokenizerFile, false, false);
        _inputNames = _session.InputMetadata.Keys.ToArray();

        if (!_inputNames.Contains("input_ids") || !_inputNames.Contains("attention_mask"))
        {
            _session.Dispose();
            throw new NotSupportedException("This sample expects ONNX inputs named input_ids and attention_mask.");
        }
    }

    public Task<bool> IsAttack(string text, CancellationToken cancellationToken)
    {
        return Task.FromResult(GetAttackScore(text, cancellationToken) >= _attackThreshold);
    }

    public double GetAttackScore(string text) => GetAttackScore(text, CancellationToken.None);

    private double GetAttackScore(string text, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var tokens = new List<long> { 1 };
            foreach (int id in _tokenizer.EncodeToIds(text))
            {
                if (tokens.Count >= 511) break;
                tokens.Add(id);
            }
            tokens.Add(2);

            var inputs = new List<NamedOnnxValue>();
            foreach (string name in _inputNames)
            {
                long[] values;
                if (name == "input_ids")
                    values = tokens.ToArray();
                else if (name == "attention_mask")
                    values = Enumerable.Repeat(1L, tokens.Count).ToArray();
                else if (name == "token_type_ids")
                    values = new long[tokens.Count];
                else
                    throw new NotSupportedException("Unsupported ONNX input '" + name + "'.");

                inputs.Add(NamedOnnxValue.CreateFromTensor(name, new DenseTensor<long>(values, [1, values.Length])));
            }

            using var results = _session.Run(inputs);
            float[] logits = results.First().AsEnumerable<float>().ToArray();
            if (logits.Length != 2 || !float.IsFinite(logits[0]) || !float.IsFinite(logits[1]))
                throw new InvalidDataException("The classifier did not return two valid scores.");

            double max = Math.Max(logits[0], logits[1]);
            double negative = Math.Exp(logits[0] - max);
            double attack = Math.Exp(logits[1] - max);
            return attack / (negative + attack);
        }
    }

    public void Dispose() => _session.Dispose();
}
