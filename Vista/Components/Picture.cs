using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Vista
{
    /// <summary>
    /// An ordinary picture (<c>&lt;image src="Art/title.png" fit="cover"&gt;</c>, no closing tag), smoothly filtered.
    /// <c>fit</c>: <c>contain</c> (default) shows all of it, <c>cover</c> fills the element and crops, <c>fill</c>
    /// stretches. <c>src</c> is relative to the document's folder and may be changed by scripts.
    /// HTML parsing turns the tag into <c>img</c>, which is the name it is registered under.
    /// </summary>
    public sealed class Picture : UIComponent
    {
        protected override void OnDraw(UIRenderer r)
        {
            string source = Text("src");
            if (source.Length == 0) return;
            Texture2D texture = r.Image(Path.Combine(UI.DocumentFolder ?? "", source));
            if (texture == null || Element.Size.X <= 0 || Element.Size.Y <= 0) return;

            Vector2 at = Element.Position, size = Element.Size;
            var part = new Rectangle(0, 0, texture.Width, texture.Height);
            string fit = Text("fit", "contain");
            float wide = size.X / texture.Width, tall = size.Y / texture.Height;
            if (fit == "cover")
            {
                float scale = Math.Max(wide, tall);
                part.Width = Math.Clamp((int)MathF.Round(size.X / scale), 1, texture.Width);
                part.Height = Math.Clamp((int)MathF.Round(size.Y / scale), 1, texture.Height);
                part.X = (texture.Width - part.Width) / 2;
                part.Y = (texture.Height - part.Height) / 2;
            }
            else if (fit != "fill")
            {
                size = new Vector2(texture.Width, texture.Height) * Math.Min(wide, tall);
                at += (Element.Size - size) / 2;
            }
            r.SetWorld(Element);
            r.SmoothQuad(texture, part, new Vector4(at.X, at.Y, size.X, size.Y), Color.White * Element.EffectiveOpacity);
        }
    }
}
