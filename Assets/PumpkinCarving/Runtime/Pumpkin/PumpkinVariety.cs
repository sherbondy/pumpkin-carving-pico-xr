using UnityEngine;

namespace PumpkinCarving
{
    public enum PumpkinKind { Classic, Tall, Cinderella, Ghost, Blue, Warty, Mini }

    /// <summary>
    /// The kinds of pumpkin you can carve: each has its own build (height, lobes, grooves, size)
    /// and skin (colours, warts, stripes). The skin is drawn by the shell shader from
    /// <see cref="Skin"/> (a = 0 keeps the classic orange).
    /// </summary>
    public static class PumpkinVariety
    {
        public static readonly PumpkinKind[] All =
        {
            PumpkinKind.Classic, PumpkinKind.Tall, PumpkinKind.Cinderella, PumpkinKind.Ghost,
            PumpkinKind.Blue, PumpkinKind.Warty, PumpkinKind.Mini,
        };

        public static string Name(PumpkinKind k)
        {
            switch (k)
            {
                case PumpkinKind.Tall: return "Tall";
                case PumpkinKind.Cinderella: return "Cinderella";
                case PumpkinKind.Ghost: return "Ghost";
                case PumpkinKind.Blue: return "Blue";
                case PumpkinKind.Warty: return "Warty";
                case PumpkinKind.Mini: return "Mini";
                default: return "Classic";
            }
        }

        /// <summary>A swatch for the picker.</summary>
        public static Color Swatch(PumpkinKind k)
        {
            switch (k)
            {
                case PumpkinKind.Tall: return new Color(0.9f, 0.42f, 0.06f);
                case PumpkinKind.Cinderella: return new Color(0.86f, 0.22f, 0.05f);
                case PumpkinKind.Ghost: return new Color(0.95f, 0.93f, 0.85f);
                case PumpkinKind.Blue: return new Color(0.55f, 0.66f, 0.68f);
                case PumpkinKind.Warty: return new Color(0.92f, 0.55f, 0.15f);
                case PumpkinKind.Mini: return new Color(1f, 0.55f, 0.08f);
                default: return new Color(1f, 0.5f, 0.08f);
            }
        }

        /// <summary>The shape of this kind of pumpkin, varied a little by <paramref name="seed"/>.</summary>
        public static PumpkinParams Params(PumpkinKind k, int seed)
        {
            var p = PumpkinParams.Hero(seed);
            p.radius = MathUtil.Range(seed * 3 + 11, 0.135f, 0.155f);
            p.heightRatio = MathUtil.Range(seed * 5 + 3, 0.74f, 0.86f);
            p.ribs = 9 + Mathf.FloorToInt(MathUtil.Hash01(seed * 9 + 1) * 4f);
            switch (k)
            {
                case PumpkinKind.Tall:
                    p.radius = MathUtil.Range(seed * 3 + 11, 0.12f, 0.135f);
                    p.heightRatio = MathUtil.Range(seed * 5 + 3, 1.08f, 1.22f);
                    p.ribs = 12;
                    p.ribDepth = 0.06f;
                    p.ribRoundness = 0.5f;
                    p.shoulder = 0.07f;
                    p.topDimple = 0.022f;
                    p.stemLength = 0.075f;
                    break;
                case PumpkinKind.Cinderella:
                    p.radius = MathUtil.Range(seed * 3 + 11, 0.16f, 0.175f);
                    p.heightRatio = MathUtil.Range(seed * 5 + 3, 0.5f, 0.58f);
                    p.ribs = 12;
                    p.ribDepth = 0.12f;
                    p.ribRoundness = 0.42f;
                    p.topDimple = 0.03f;
                    p.topDimpleWidth = 0.55f;
                    p.stemLength = 0.035f;
                    p.stemRadius = 0.012f;
                    break;
                case PumpkinKind.Ghost:
                    p.heightRatio = MathUtil.Range(seed * 5 + 3, 0.8f, 0.9f);
                    p.ribs = 11;
                    p.ribDepth = 0.05f;
                    p.ribRoundness = 0.7f;
                    break;
                case PumpkinKind.Blue:
                    p.radius = MathUtil.Range(seed * 3 + 11, 0.15f, 0.165f);
                    p.heightRatio = MathUtil.Range(seed * 5 + 3, 0.58f, 0.66f);
                    p.ribs = 11;
                    p.ribDepth = 0.1f;
                    p.ribRoundness = 0.48f;
                    p.stemLength = 0.045f;
                    break;
                case PumpkinKind.Warty:
                    p.heightRatio = MathUtil.Range(seed * 5 + 3, 0.86f, 0.98f);
                    p.ribs = 9;
                    p.ribDepth = 0.07f;
                    p.irregularity = 0.05f;
                    p.stemLength = 0.08f;
                    break;
                case PumpkinKind.Mini:
                    p.radius = MathUtil.Range(seed * 3 + 11, 0.095f, 0.105f);
                    p.heightRatio = MathUtil.Range(seed * 5 + 3, 0.58f, 0.66f);
                    p.ribs = 10;
                    p.ribDepth = 0.12f;
                    p.ribRoundness = 0.45f;
                    p.topDimple = 0.022f;
                    p.stemLength = 0.05f;
                    p.stemRadius = 0.011f;
                    p.wallThickness = 0.017f;
                    break;
            }
            return p;
        }

        /// <summary>Skin colours for the shell shader: (A main, B shade, params: warts, stripes, groove darkening, gloss).</summary>
        public static (Vector4 a, Vector4 b, Vector4 p) Skin(PumpkinKind k)
        {
            switch (k)
            {
                case PumpkinKind.Tall:
                    return (new Vector4(0.78f, 0.2f, 0.012f, 1f), new Vector4(0.5f, 0.09f, 0.005f, 1f), new Vector4(0f, 0.15f, 0.9f, 0.4f));
                case PumpkinKind.Cinderella:
                    return (new Vector4(0.72f, 0.09f, 0.012f, 1f), new Vector4(0.45f, 0.04f, 0.006f, 1f), new Vector4(0f, 0f, 1.1f, 0.35f));
                case PumpkinKind.Ghost:
                    return (new Vector4(0.86f, 0.84f, 0.74f, 1f), new Vector4(0.68f, 0.66f, 0.56f, 1f), new Vector4(0f, 0.05f, 0.5f, 0.5f));
                case PumpkinKind.Blue:
                    return (new Vector4(0.24f, 0.38f, 0.44f, 1f), new Vector4(0.12f, 0.22f, 0.27f, 1f), new Vector4(0f, 0.1f, 0.8f, 0.25f));
                case PumpkinKind.Warty:
                    return (new Vector4(0.85f, 0.24f, 0.02f, 1f), new Vector4(0.52f, 0.13f, 0.01f, 1f), new Vector4(1f, 0f, 0.8f, 0.3f));
                case PumpkinKind.Mini:
                    return (new Vector4(0.95f, 0.24f, 0.01f, 1f), new Vector4(0.66f, 0.11f, 0.005f, 1f), new Vector4(0f, 0.25f, 1f, 0.5f));
                default:
                    return (Vector4.zero, Vector4.zero, Vector4.zero);
            }
        }

        public static void Apply(Pumpkin p, PumpkinKind k)
        {
            var (a, b, prm) = Skin(k);
            p.SkinA = a;
            p.SkinB = b;
            p.SkinParams = prm;
            p.Kind = k;
        }
    }
}
