using System.Threading.Tasks;
using PeglinModHub.Core;
using UnityEngine;

namespace PeglinModHub
{
    /// <summary>A picture from a mod's page, still or moving.</summary>
    internal sealed class Picture
    {
        /// <summary>About 4K; anything bigger isn't worth the memory.</summary>
        private const int MaxPixels = 3840 * 2160;

        /// <summary>A moving one is kept unpacked several times over, so it's held to 1080p.</summary>
        private const int MaxMovingPixels = 1920 * 1080;

        private Gif _gif;
        private Task<float> _drawing;
        private float _due;

        internal bool Loading = true;

        /// <summary>The screen that wanted it has closed.</summary>
        internal bool Unwanted;

        /// <summary>Null until it's loaded, and if it can't be shown.</summary>
        internal Texture2D Texture { get; private set; }

        /// <summary>Call from a worker thread if it's moving, as the first frame is drawn here.</summary>
        internal static Gif OpenGif(byte[] file)
        {
            Gif gif = Gif.Open(file);
            return gif != null && gif.Next() > 0 ? gif : null;
        }

        internal static PictureKind Check(byte[] file)
        {
            PictureKind kind = PictureFile.Read(file, out int width, out int height);
            return width <= 8192 && height <= 8192 && (long)width * height <= (kind == PictureKind.Moving ? MaxMovingPixels : MaxPixels) ? kind : PictureKind.Unknown;
        }

        internal void ShowStill(byte[] file)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            if (texture.LoadImage(file, true)) Texture = texture;
            else Object.Destroy(texture);
        }

        internal void ShowMoving(Gif gif)
        {
            _gif = gif;
            Texture = new Texture2D(gif.Width, gif.Height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            Upload();
        }

        private void Upload()
        {
            Texture.LoadRawTextureData(_gif.Pixels);
            Texture.Apply(false);
        }

        /// <summary>Call every frame while it's on screen. Each frame of a GIF is drawn on another thread, ahead of time.</summary>
        internal void Play()
        {
            if (_gif == null || Texture == null) return;
            if (_drawing == null)
            {
                _drawing = Task.Run(() => _gif.Next());
                return;
            }
            if (!_drawing.IsCompleted || Time.unscaledTime < _due) return;
            if (_drawing.IsFaulted || _drawing.Result <= 0)
            {
                // It stays on the frame it reached.
                Plugin.Log.LogWarning($"A moving picture stopped: {_drawing.Exception?.GetBaseException().Message ?? "no frames"}");
                _gif = null;
                return;
            }
            Upload();
            _due = Time.unscaledTime + _drawing.Result;
            _drawing = Task.Run(() => _gif.Next());
        }

        internal void Release()
        {
            Unwanted = true;
            if (Texture != null) Object.Destroy(Texture);
            Texture = null;
        }
    }

    /// <summary>Keeps a moving picture moving for as long as it's shown.</summary>
    internal sealed class PicturePlayer : MonoBehaviour
    {
        internal Picture Picture;
        private CanvasRenderer _renderer;

        private void Awake() => _renderer = GetComponent<CanvasRenderer>();

        private void Update()
        {
            // Nothing is drawn while it's scrolled out of view.
            if (_renderer == null || !_renderer.cull) Picture?.Play();
        }
    }
}
