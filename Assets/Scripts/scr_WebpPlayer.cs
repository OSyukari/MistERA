using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using MistEra.Webp;

/// <summary>
/// Streams an animated .webp (asset path, same as AssetsLoader.LoadTextureCoroutine) into one reused texture on a RawImage.
/// Deliberately bypasses the texture cache: it holds only the compressed file, libwebp's one composited canvas and one
/// texture. The next frame is decoded on a worker thread while the current one is shown; the main thread only uploads.
/// Disabling the object frees everything; enabling it again reloads the last requested path.
/// Composite mode (PlayComposite): plays a layered portrait whose animated layers are .webp files (WebpCompositeSession), shown as a
/// RenderTexture on the same RawImage.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class scr_WebpPlayer : MonoBehaviour
{
    public RawImage target;
    /// <summary>Optional: receives the animation's aspect ratio on load.</summary>
    public AspectRatioFitter fitter;
    public bool loop = true;
    public bool paused = false;
    /// <summary>Keep playing while Time.timeScale is 0.</summary>
    public bool useUnscaledTime = true;
    public float speed = 1f;

    [Header("Debug")]
    /// <summary>Debug only: absolute file system path (not a serializer short name), played via PlayFile.</summary>
    public string debugPathOverride = "";
    /// <summary>Debug only: play debugPathOverride on Start.</summary>
    public bool playDebugOnStart = false;

    /// <summary>Raised on the main thread when the first frame of a newly requested path is shown.</summary>
    public event Action<scr_WebpPlayer> OnLoaded;

    /// <summary>The .webp path, or the composite key in composite mode.</summary>
    public string CurrentPath { get; private set; } = "";
    /// <summary>The requested animation is on screen (in composite mode: the current composite, not the one it replaces).</summary>
    public bool IsShowing => _compositeRecipe != null ? _compositeShown : _shownAny;
    /// <summary>Loading or waiting for the first frame. False once shown, failed, or stopped.</summary>
    public bool IsBusy => _compositeRecipe != null
        ? _composite != null && !_compositeShown
        : _loading != null || (_session != null && !_shownAny && !_finished);
    public int Width => _composite != null ? _composite.Width : (_session != null ? _session.Width : 0);
    public int Height => _composite != null ? _composite.Height : (_session != null ? _session.Height : 0);
    /// <summary>Single .webp mode only (composite mode shows a RenderTexture).</summary>
    public Texture2D Texture => _texture;

    private WebpAnimSession _session;
    private Task<WebpAnimSession> _loading;
    private Task<(bool ok, WebpAnimSession.Frame frame)> _pending;
    private Texture2D _texture;

    private bool _wantPlay;     // a path was requested; reload it on enable
    private bool _isFilePath;   // CurrentPath is an absolute file path (PlayFile), not an asset path
    private bool _shownAny;     // first frame presented
    private bool _finished;     // non-looping playback reached the end (or failed)

    // composite mode (PlayComposite): layered portrait with animated .webp layers
    private AnimatedCompositeRecipe _compositeRecipe;   // kept to rebuild on enable
    private WebpCompositeSession _composite;
    private WebpCompositeSession _compositeOutgoing;    // previous composite, still on screen until _composite is ready
    private bool _compositeShown;                       // _composite is the one on screen

    // loop-local timeline in ms; libwebp timestamps are frame end times
    private float _clock;
    private float _frameStart;
    private float _frameEnd;

    private void Awake()
    {
        if (target == null) target = GetComponent<RawImage>();
        if (target != null && target.texture == null) target.enabled = false;
    }

    private void Start()
    {
        if (playDebugOnStart && !string.IsNullOrEmpty(debugPathOverride)) PlayFile(debugPathOverride);
    }

    /// <summary>Starts playing the .webp at the asset path. Same path while already loaded/loading does nothing.</summary>
    public void Play(string path)
    {
        Play(path, false);
    }

    /// <summary>Starts playing the .webp at an absolute file system path, skipping the serializer lookup.</summary>
    public void PlayFile(string fullPath)
    {
        Play(fullPath, true);
    }

    private void Play(string path, bool isFilePath)
    {
        if (string.IsNullOrEmpty(path))
        {
            Stop();
            return;
        }
        if (path == CurrentPath && isFilePath == _isFilePath && (_session != null || _loading != null)) return;

        Release();
        _compositeRecipe = null;
        CurrentPath = path;
        _isFilePath = isFilePath;
        _wantPlay = true;
        if (isActiveAndEnabled) BeginLoad();
    }

    /// <summary>
    /// Plays a layered composite with animated .webp layers (CharaPortrait_ImageSprite). Same key while playing does nothing. A new key
    /// keeps the previous composite on screen until the new one has its first frames, and its layers playing the same file keep running.
    /// </summary>
    public void PlayComposite(AnimatedCompositeRecipe recipe)
    {
        if (recipe == null || recipe.CanvasWidth <= 0 || recipe.CanvasHeight <= 0)
        {
            Stop();
            return;
        }
        if (_compositeRecipe != null && recipe.Key == CurrentPath && _composite != null) return;

        if (_compositeRecipe == null) Release();   // single .webp → composite
        _compositeRecipe = recipe;
        CurrentPath = recipe.Key;
        _isFilePath = false;
        _wantPlay = true;
        _finished = false;
        if (isActiveAndEnabled) StartComposite();
    }

    private void StartComposite()
    {
        var previous = _composite;
        _composite = new WebpCompositeSession(_compositeRecipe, previous, ResolveFullPath);
        if (previous != null)
        {
            if (_compositeShown)
            {
                // the previous composite stays on screen (frozen) until the new one is ready
                _compositeOutgoing?.Dispose();
                _compositeOutgoing = previous;
            }
            else
            {
                previous.Dispose();
            }
        }
        _compositeShown = false;
    }

    /// <summary>Stops playback, hides the image and frees the decoder and texture.</summary>
    public void Stop()
    {
        Release();
        _compositeRecipe = null;
        CurrentPath = "";
        _isFilePath = false;
        _wantPlay = false;
    }

    private void OnEnable()
    {
        if (!_wantPlay) return;
        if (_compositeRecipe != null)
        {
            if (_composite == null) StartComposite();
        }
        else if (_session == null && _loading == null)
        {
            BeginLoad();
        }
    }

    private void OnDisable()
    {
        Release();
    }

    private void OnDestroy()
    {
        Release();
    }

    private void BeginLoad()
    {
        string fullPath = _isFilePath ? (File.Exists(CurrentPath) ? CurrentPath : null) : ResolveFullPath(CurrentPath);
        if (fullPath == null)
        {
            Debug.LogError($"scr_WebpPlayer cannot find webp asset [{CurrentPath}]");
            _wantPlay = false;
            return;
        }
        _loading = Task.Run(() => WebpAnimSession.Open(fullPath));
    }

    private void Update()
    {
        if (_composite != null)
        {
            UpdateComposite();
            return;
        }

        if (_loading != null)
        {
            if (!_loading.IsCompleted) return;
            var loaded = _loading;
            _loading = null;
            if (loaded.Status != TaskStatus.RanToCompletion)
            {
                Debug.LogError($"scr_WebpPlayer failed to load [{CurrentPath}]: {loaded.Exception?.GetBaseException().Message}");
                return;
            }
            StartSession(loaded.Result);
        }

        if (_session == null || _finished) return;

        if (_shownAny && !paused)
            _clock += (useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime) * 1000f * speed;

        if (_pending == null || !_pending.IsCompleted) return;
        if (_shownAny && (paused || _clock < _frameEnd)) return;

        var decoded = _pending;
        _pending = null;
        if (decoded.Status != TaskStatus.RanToCompletion || !decoded.Result.ok)
        {
            Debug.LogError($"scr_WebpPlayer decode error on [{CurrentPath}]: {decoded.Exception?.GetBaseException().Message}");
            _finished = true;
            return;
        }
        Present(decoded.Result.frame);
    }

    private void UpdateComposite()
    {
        float delta = paused ? 0f : (useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime) * 1000f * speed;
        _composite.Tick(delta);

        if (_composite.Failed)
        {
            Debug.LogError($"scr_WebpPlayer composite [{CurrentPath}] failed: {_composite.Error}");
            _composite.Dispose();
            _composite = null;
            _finished = true;
            return;
        }
        if (!_composite.Ready) return;

        _composite.Render();
        if (_compositeShown) return;

        _compositeShown = true;
        _shownAny = true;
        target.texture = _composite.Texture;
        target.uvRect = new Rect(0, 0, 1, 1);   // the RenderTexture is already upright
        target.enabled = true;
        if (fitter != null) fitter.aspectRatio = (float)_composite.Width / _composite.Height;
        if (_compositeOutgoing != null)
        {
            _compositeOutgoing.Dispose();
            _compositeOutgoing = null;
        }
        OnLoaded?.Invoke(this);
    }

    private void StartSession(WebpAnimSession session)
    {
        _session = session;
        _texture = new Texture2D(session.Width, session.Height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            name = $"webp_{Path.GetFileNameWithoutExtension(CurrentPath)}"
        };

        target.texture = _texture;
        target.uvRect = new Rect(0, 1, 1, -1);   // libwebp rows are top-down, Unity textures bottom-up
        target.enabled = false;                  // shown with the first frame
        if (fitter != null) fitter.aspectRatio = (float)session.Width / session.Height;

        _clock = _frameStart = _frameEnd = 0;
        _shownAny = false;
        _finished = false;
        ScheduleDecode();
    }

    private void ScheduleDecode()
    {
        var session = _session;
        _pending = Task.Run(() =>
        {
            bool ok = session.DecodeNext(out var frame);
            return (ok, frame);
        });
    }

    private void Present(WebpAnimSession.Frame frame)
    {
        // the canvas pointer is valid until the next DecodeNext, which is only scheduled after this upload
        _texture.LoadRawTextureData(frame.Pixels, _session.ByteSize);
        _texture.Apply(false);

        if (frame.Wrapped)
        {
            _clock -= _frameEnd;   // _frameEnd of the last frame = loop duration
            _frameEnd = 0;
        }
        _frameStart = _frameEnd;
        _frameEnd = frame.Timestamp;
        // decode fell behind: give this frame its full duration instead of fast-forwarding
        if (_clock > _frameEnd) _clock = _frameStart;

        if (!_shownAny)
        {
            _shownAny = true;
            target.enabled = true;
            OnLoaded?.Invoke(this);
        }

        if (frame.IsLast && (!loop || _session.FrameCount <= 1)) _finished = true;
        else ScheduleDecode();
    }

    /// <summary>Frees decoders and textures but keeps CurrentPath / _wantPlay and the composite recipe (used by OnDisable).</summary>
    private void Release()
    {
        if (_composite != null || _compositeOutgoing != null)
        {
            if (target != null) target.texture = null;
            _composite?.Dispose();
            _compositeOutgoing?.Dispose();
            _composite = null;
            _compositeOutgoing = null;
        }
        _compositeShown = false;

        if (_loading != null)
        {
            var loading = _loading;
            _loading = null;
            loading.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose(); });
        }

        if (_session != null)
        {
            var session = _session;
            _session = null;
            // never delete the native decoder while a worker is still decoding with it
            if (_pending != null && !_pending.IsCompleted) _pending.ContinueWith(_ => session.Dispose());
            else session.Dispose();
        }
        _pending = null;

        if (_texture != null)
        {
            if (target != null && target.texture == _texture) target.texture = null;
            Destroy(_texture);
            _texture = null;
        }
        if (target != null) target.enabled = false;

        _shownAny = false;
        _finished = false;
    }

    /// <summary>Same lookup + renamed-path fallback as AssetsLoader.LoadTextureCoroutine. Null when not found.</summary>
    internal static string ResolveFullPath(string path)
    {
        var serializer = scr_System_Serializer.current;
        string full = serializer.GetFullPath(path);
        if (full != path) return full;
        if (File.Exists(path)) return path;

        var pathsplit = path.Split('/');
        if (pathsplit.Length >= 3)
        {
            var segm2 = $"{pathsplit[^2]}/{pathsplit[^1]}";
            var segm2full = serializer.GetFullPath(segm2);
            if (segm2full != segm2) return segm2full;
        }
        if (pathsplit.Length >= 2)
        {
            var segm1 = pathsplit[^1];
            var segm1full = serializer.GetFullPath(segm1);
            if (segm1full != segm1) return segm1full;
        }
        return null;
    }
}
