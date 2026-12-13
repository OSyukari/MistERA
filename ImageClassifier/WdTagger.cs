using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

/// <summary>
/// In-process WD14 tagger: the C# port of Tools/comfy/mistera_wd14_scored/scored_tagger.py (same preprocessing, thresholds and
/// result shape), run with ONNX Runtime on DirectML (any DX12 GPU) or the CPU. Replaces ComfyUI for the standalone app.
/// </summary>
sealed class WdTagger(string modelsDirectory) : IImageTagger
{
    const string RatingCategory = "9";
    const string CharacterCategory = "4";

    InferenceSession session;
    string loadedModel;
    string inputName, outputName;
    int size;
    string[] names, categories;

    public string Name => "WD14 tagger";
    /// <summary>"DirectML" or "CPU" once prepared.</summary>
    public string Provider { get; private set; }

    /// <summary>Loads the model; again only for another model (one tagger serves several folders, see SharedTagger).</summary>
    public Task PrepareAsync(string model, CancellationToken ct) => Task.Run(() =>
    {
        if (session != null && loadedModel == model) return;
        session?.Dispose();
        session = null;
        string basePath = Path.Combine(modelsDirectory, model);
        if (!File.Exists(basePath + ".onnx") || !File.Exists(basePath + ".csv"))
            throw new FileNotFoundException($"Model files not found: {basePath}.onnx / {basePath}.csv");
        ReadTags(basePath + ".csv");
        ct.ThrowIfCancellationRequested();
        session = CreateSession(basePath + ".onnx");
        loadedModel = model;
    }, ct);

    void ReadTags(string csvPath)
    {
        // tag_id,name,category,count (selected_tags.csv)
        var n = new List<string>();
        var c = new List<string>();
        bool header = true;
        foreach (var line in File.ReadLines(csvPath))
        {
            if (header) { header = false; continue; }
            var fields = line.Split(',');
            if (fields.Length < 3) continue;
            n.Add(fields[1]);
            c.Add(fields[2]);
        }
        names = n.ToArray();
        categories = c.ToArray();
    }

    /// <summary>DirectML session if it can actually run (checked with one dummy inference), otherwise CPU.</summary>
    InferenceSession CreateSession(string modelPath)
    {
        try
        {
            // onnxruntime.dll loads DirectML.dll by name; in the single-file build both are extracted next to each other, not next to
            // the exe, so it is loaded here by path first (else Windows may pick System32's older DirectML.dll)
            NativeLibrary.TryLoad("DirectML.dll", typeof(InferenceSession).Assembly, DllImportSearchPath.AssemblyDirectory, out _);
            var options = new SessionOptions { EnableMemoryPattern = false, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL };
            options.AppendExecutionProvider_DML(0);
            var gpu = new InferenceSession(modelPath, options);
            ReadModelShape(gpu);
            gpu.Run(new[] { NamedOnnxValue.CreateFromTensor(inputName, new DenseTensor<float>(new[] { 1, size, size, 3 })) }).Dispose();
            Provider = "DirectML";
            return gpu;
        }
        catch (Exception e) when (e is OnnxRuntimeException || e is DllNotFoundException || e is EntryPointNotFoundException)
        {
            var cpu = new InferenceSession(modelPath);
            ReadModelShape(cpu);
            Provider = "CPU";
            return cpu;
        }
    }

    void ReadModelShape(InferenceSession s)
    {
        foreach (var input in s.InputMetadata)
        {
            inputName = input.Key;
            size = input.Value.Dimensions[1];   // NHWC
            break;
        }
        foreach (var output in s.OutputMetadata)
        {
            outputName = output.Key;
            break;
        }
    }

    public Task<Dictionary<string, ImageTagResult>> TagBatchAsync(IReadOnlyList<string> absolutePaths, string model,
        float threshold, float characterThreshold, IEnumerable<string> excludeTags, CancellationToken ct) => Task.Run(() =>
    {
        var exclude = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tag in excludeTags)
            if (!string.IsNullOrWhiteSpace(tag)) exclude.Add(tag.Trim());

        // decoding and resizing is the slow CPU part: done for the whole batch in parallel, inference after it one image at a time
        var inputs = new DenseTensor<float>[absolutePaths.Count];
        var errors = new string[absolutePaths.Count];
        Parallel.For(0, absolutePaths.Count, new ParallelOptions { CancellationToken = ct }, i =>
        {
            try { inputs[i] = Prepare(absolutePaths[i]); }
            catch (Exception e) { errors[i] = $"{e.GetType().Name}: {e.Message}"; }
        });

        var results = new Dictionary<string, ImageTagResult>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < absolutePaths.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (errors[i] != null) { results[absolutePaths[i]] = new ImageTagResult { error = errors[i] }; continue; }
            try
            {
                using var output = session.Run(new[] { NamedOnnxValue.CreateFromTensor(inputName, inputs[i]) }, new[] { outputName });
                results[absolutePaths[i]] = Score(output[0].AsTensor<float>(), threshold, characterThreshold, exclude);
                inputs[i] = null;
            }
            catch (OnnxRuntimeException e) { results[absolutePaths[i]] = new ImageTagResult { error = $"{e.GetType().Name}: {e.Message}" }; }
        }
        return results;
    }, ct);

    /// <summary>tag_image: rating holds every rating class; general / character only tags above their threshold; each sorted by score.</summary>
    ImageTagResult Score(Tensor<float> probs, float threshold, float characterThreshold, HashSet<string> exclude)
    {
        var rating = new List<(string, float)>();
        var general = new List<(string, float)>();
        var character = new List<(string, float)>();
        for (int i = 0; i < names.Length && i < probs.Length; i++)
        {
            float prob = probs.GetValue(i);
            if (categories[i] == RatingCategory) rating.Add((names[i], prob));
            else if (exclude.Contains(names[i])) continue;
            else if (categories[i] == CharacterCategory) { if (prob > characterThreshold) character.Add((names[i], prob)); }
            else if (prob > threshold) general.Add((names[i], prob));
        }
        return new ImageTagResult { rating = Ordered(rating), general = Ordered(general), character = Ordered(character) };
    }

    static Dictionary<string, float> Ordered(List<(string name, float prob)> items)
    {
        // stable sort by descending score, like Python's sorted(); scores rounded to 4 places
        var order = new int[items.Count];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        Array.Sort(order, (a, b) => items[a].prob != items[b].prob ? items[b].prob.CompareTo(items[a].prob) : a.CompareTo(b));
        var result = new Dictionary<string, float>(order.Length);
        foreach (int i in order) result[items[i].name] = (float)Math.Round(items[i].prob, 4);
        return result;
    }

    /// <summary>
    /// open_image_rgb + _prepare: first frame, transparency composited on white, fit into a white square of the model size with
    /// Pillow's Lanczos, BGR float32 0-255, NHWC with batch 1.
    /// </summary>
    DenseTensor<float> Prepare(string path)
    {
        var (rgb, width, height) = DecodeRgbOnWhite(path);
        double ratio = (double)size / Math.Max(width, height);
        int newWidth = Math.Max(1, (int)(width * ratio)), newHeight = Math.Max(1, (int)(height * ratio));
        rgb = PilResample.Lanczos(rgb, width, height, newWidth, newHeight);
        int left = (size - newWidth) / 2, top = (size - newHeight) / 2;

        var tensor = new DenseTensor<float>(new[] { 1, size, size, 3 });
        var span = tensor.Buffer.Span;
        span.Fill(255f);
        for (int y = 0; y < newHeight; y++)
        {
            int o = ((top + y) * size + left) * 3, i = y * newWidth * 3;
            for (int x = 0; x < newWidth; x++, o += 3, i += 3)
            {
                span[o] = rgb[i + 2];
                span[o + 1] = rgb[i + 1];
                span[o + 2] = rgb[i];
            }
        }
        return tensor;
    }

    /// <summary>First frame as packed RGB; alpha composited on white like PIL's paste with mask. No color profile conversion
    /// (Pillow ignores ICC profiles too).</summary>
    static (byte[] rgb, int width, int height) DecodeRgbOnWhite(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException("unsupported or unreadable image");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var result = codec.GetPixels(info, out byte[] rgba);
        if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
            throw new InvalidDataException("image decode failed: " + result);
        var rgb = new byte[info.Width * info.Height * 3];
        for (int i = 0, o = 0; i < rgba.Length; i += 4, o += 3)
        {
            byte a = rgba[i + 3];
            rgb[o] = Blend(rgba[i], a);
            rgb[o + 1] = Blend(rgba[i + 1], a);
            rgb[o + 2] = Blend(rgba[i + 2], a);
        }
        return (rgb, info.Width, info.Height);
    }

    /// <summary>PIL paste with mask onto white: DIV255(255 * (255 - a) + value * a).</summary>
    static byte Blend(byte value, byte alpha)
    {
        if (alpha == 255) return value;
        int v = value * alpha + 255 * (255 - alpha) + 128;
        return (byte)((v + (v >> 8)) >> 8);
    }

    public void Dispose() => session?.Dispose();
}

/// <summary>Lends one WdTagger to an ImageTagTask run, which disposes its tagger at the end: the model stays loaded for the next folder.</summary>
sealed class SharedTagger(WdTagger tagger) : IImageTagger
{
    public string Name => tagger.Name;
    public Task PrepareAsync(string model, CancellationToken ct) => tagger.PrepareAsync(model, ct);
    public Task<Dictionary<string, ImageTagResult>> TagBatchAsync(IReadOnlyList<string> absolutePaths, string model,
        float threshold, float characterThreshold, IEnumerable<string> excludeTags, CancellationToken ct) =>
        tagger.TagBatchAsync(absolutePaths, model, threshold, characterThreshold, excludeTags, ct);
    public void Dispose() { }
}
