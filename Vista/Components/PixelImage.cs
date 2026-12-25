using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>
    /// Pixel art (<c>&lt;pixel-image src="Icons/axe.png"&gt;</c>): the image centred in the element, as large as fits in
    /// whole multiples of its own pixels, with hard edges. <c>src</c> is relative to the document's folder and may be
    /// changed by scripts at any time; an empty one draws nothing.
    /// </summary>
    public sealed class PixelImage : UIComponent
    {
        protected override void OnDraw(UIRenderer r)
        {
            string source = Text("src");
            if (source.Length == 0) return;
            Texture2D texture = r.Image(Path.Combine(UI.DocumentFolder ?? "", source));
            if (texture == null) return;
            float fit = Math.Min(Element.Size.X / texture.Width, Element.Size.Y / texture.Height);
            if (fit >= 1) fit = MathF.Floor(fit);
            var size = new Vector2(texture.Width, texture.Height) * fit;
            Vector2 at = Element.Position + (Element.Size - size) / 2;
            r.SetWorld(Element);
            r.PixelQuad(texture, new Vector4(MathF.Round(at.X), MathF.Round(at.Y), size.X, size.Y),
                        Color.White * Element.EffectiveOpacity);
        }
    }
}
