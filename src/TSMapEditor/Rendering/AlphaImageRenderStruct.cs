using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TSMapEditor.Rendering;

internal readonly record struct AlphaImageRenderStruct(Texture2D Texture, Rectangle DrawRectangle);
