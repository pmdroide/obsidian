using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Engine.Editor
{
    public enum UiPreviewBackdrop { Dark, Light, Checker, Scene }

    /// <summary>Settled shows the screen with its entrances finished; Playing animates it.</summary>
    public enum UiPreviewMotion { Settled, Playing }

    /// <summary>A class put on (or taken off) an element of the preview only, such as <c>v-hover</c>.</summary>
    public readonly record struct UiPreviewState(int Element, string Class, bool On);

    public sealed record UiPreviewOptions
    {
        public int Width { get; init; } = 1920;
        public int Height { get; init; } = 1080;
        public UiPreviewBackdrop Backdrop { get; init; } = UiPreviewBackdrop.Dark;
        public UiPreviewMotion Motion { get; init; } = UiPreviewMotion.Settled;
        /// <summary>The moment endless animations show while settled, in seconds.</summary>
        public float Time { get; init; } = 1f;
        public IReadOnlyCollection<int> Hidden { get; init; } = Array.Empty<int>();
        public IReadOnlyList<UiPreviewState> States { get; init; } = Array.Empty<UiPreviewState>();
    }

    /// <summary>An element moved (and resized) on screen only, while the mouse drags it. Pixels of the preview.</summary>
    public readonly record struct UiPreviewDrag(int Element, Vector2 Offset, Vector2? Size);

    /// <summary>
    /// Where one element of the preview is. <see cref="Id"/> is its number in the source (<c>UISource</c>), and
    /// <see cref="Position"/>/<see cref="Size"/> are its box in UI units before transforms.
    /// </summary>
    public sealed record UiPreviewElement(int Id, Vector2 Position, Vector2 Size, Vector2[] Corners, Rectangle? Clip,
        bool Visible, bool PointerEvents, bool Transformed, bool Scrolls);

    /// <summary>The preview's elements in paint order (the last is in front). Corners and clips are pixels.</summary>
    public sealed record UiPreviewLayout(int Revision, int Width, int Height, float Scale,
        IReadOnlyList<UiPreviewElement> Elements, string Error)
    {
        public static readonly UiPreviewLayout Empty =
            new UiPreviewLayout(0, 0, 0, 1, Array.Empty<UiPreviewElement>(), null);
    }
}
