using UnityEngine;

namespace Limen
{
    /// <summary>
    /// Director's Cut palettes for LIMEN:
    /// 60/30/10 value & chroma hierarchy, S <= 0.70, V in [0.15, 0.92],
    /// cool-shifted shadow hues (+20..30 deg), desaturated giant finale props (-25% sat)
    /// so the miniature Attic stays the brightest focal center.
    /// </summary>
    public static class LimenPalette
    {
        public struct SkyFogSpec
        {
            public Color Zenith;
            public Color MidSky;
            public Color Horizon;
            public Color GroundFog;
            public Color SunColor;
            public Vector3 SunDir;
            public float SunSize;
            public float HorizonGlow;
            public float FogStart;
            public float FogDensity;
        }

        public struct TriToneSpec
        {
            public Color Top;
            public Color LitSide;
            public Color DarkSide;
            public Color BottomTint;
            public Vector3 LightDir;
            public float HeightMin;
            public float HeightMax;
            public float HeightStrength;
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }

        // ---- ATTIC HUB (Warm Cedar & Sunlit Plaster, Cool Slate Shadows, Amber Accent) ----
        public static readonly TriToneSpec AtticPlaster = new TriToneSpec
        {
            Top = Hex("#E2D8C8"),
            LitSide = Hex("#D3C5B2"),
            DarkSide = Hex("#5D6673"),
            BottomTint = Hex("#454C59"),
            LightDir = new Vector3(0.58f, 0.65f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 3.6f,
            HeightStrength = 0.34f
        };

        public static readonly TriToneSpec AtticRug = new TriToneSpec
        {
            Top = Hex("#C2B094"),
            LitSide = Hex("#A99679"),
            DarkSide = Hex("#555661"),
            BottomTint = Hex("#494A55"),
            LightDir = new Vector3(0.58f, 0.65f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 0.5f,
            HeightStrength = 0.14f
        };

        public static readonly TriToneSpec AtticCedar = new TriToneSpec
        {
            Top = Hex("#976C4E"),
            LitSide = Hex("#7C553B"),
            DarkSide = Hex("#3D4250"),
            BottomTint = Hex("#303542"),
            LightDir = new Vector3(0.58f, 0.65f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 3.4f,
            HeightStrength = 0.30f
        };

        public static readonly TriToneSpec AtticFloor = new TriToneSpec
        {
            Top = Hex("#8E684B"),
            LitSide = Hex("#704F38"),
            DarkSide = Hex("#3C414F"),
            BottomTint = Hex("#323744"),
            LightDir = new Vector3(0.58f, 0.65f, -0.49f).normalized,
            HeightMin = -0.2f,
            HeightMax = 1.0f,
            HeightStrength = 0.14f
        };

        public static readonly Color WarmAmberSafe = Hex("#DC9348");
        public static readonly Color SoftBrass = Hex("#C4A15C");
        public static readonly Color SunbeamColor = new Color(0.95f, 0.85f, 0.62f, 0.15f);
        public static readonly Color DustMoteColor = new Color(0.94f, 0.87f, 0.72f, 0.62f);

        // Deep warm-indigo twilight gradient above the giant bookshelf (replaces flat gray slab!)
        public static readonly SkyFogSpec AtticFinaleSky = new SkyFogSpec
        {
            Zenith = Hex("#19213A"),
            MidSky = Hex("#313A5C"),
            Horizon = Hex("#C9966D"),
            GroundFog = Hex("#524959"),
            SunColor = Hex("#F2C98A"),
            SunDir = new Vector3(0.45f, 0.34f, 0.82f).normalized,
            SunSize = 0.008f,
            HorizonGlow = 0.84f,
            FogStart = 26f,
            FogDensity = 0.0044f
        };

        // Giant bookshelf props recede into warm twilight haze so miniature Attic dominates focus!
        public static readonly SkyFogSpec GiantBackdropFog = new SkyFogSpec
        {
            Zenith = Hex("#222A46"),
            MidSky = Hex("#424969"),
            Horizon = Hex("#C69A76"),
            GroundFog = Hex("#5D5260"),
            SunColor = Hex("#F2C98A"),
            SunDir = new Vector3(0.45f, 0.34f, 0.82f).normalized,
            SunSize = 0.008f,
            HorizonGlow = 0.80f,
            FogStart = 9.5f,
            FogDensity = 0.0155f
        };

        // Deep starlight night sky revealed right after the 0.50s total-blackout finale beat (ZERO warm sun halo!)
        public static readonly SkyFogSpec AtticStarlightSky = new SkyFogSpec
        {
            Zenith = Hex("#050816"),
            MidSky = Hex("#0B1228"),
            Horizon = Hex("#151F3E"),
            GroundFog = Hex("#070B1A"),
            SunColor = Hex("#151F3E"),
            SunDir = new Vector3(0.0f, 0.95f, 0.31f).normalized,
            SunSize = 0.0005f,
            HorizonGlow = 0.0f,
            FogStart = 24f,
            FogDensity = 0.0040f
        };

        // Midnight indigo fog applied to the giant bookshelf & turned-off brass lamp during starlight finale (extinguishes lamp-wall halo completely!)
        public static readonly SkyFogSpec GiantStarlightBackdropFog = new SkyFogSpec
        {
            Zenith = Hex("#060A18"),
            MidSky = Hex("#0C142C"),
            Horizon = Hex("#162244"),
            GroundFog = Hex("#090E20"),
            SunColor = Hex("#162244"),
            SunDir = new Vector3(0.0f, 0.95f, 0.31f).normalized,
            SunSize = 0.0005f,
            HorizonGlow = 0.0f,
            FogStart = 4.5f,
            FogDensity = 0.030f
        };

        // Wordless 3x2 Carved Walnut & Brass Keepsake Wall Plaque Palettes
        public static readonly TriToneSpec PlaqueWalnut = new TriToneSpec
        {
            Top = Hex("#5E4331"),
            LitSide = Hex("#4B3426"),
            DarkSide = Hex("#282124"),
            BottomTint = Hex("#211C20"),
            LightDir = new Vector3(0.58f, 0.65f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 3.2f,
            HeightStrength = 0.24f
        };

        public static readonly TriToneSpec PlaqueBronzeRecessed = new TriToneSpec
        {
            Top = Hex("#4A4440"),
            LitSide = Hex("#3A3533"),
            DarkSide = Hex("#242327"),
            BottomTint = Hex("#1F1F24"),
            LightDir = new Vector3(0.58f, 0.65f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 3.2f,
            HeightStrength = 0.16f
        };

        public static readonly TriToneSpec PlaqueBrassLit = new TriToneSpec
        {
            Top = Hex("#E2B866"),
            LitSide = Hex("#C6943E"),
            DarkSide = Hex("#5D472A"),
            BottomTint = Hex("#473621"),
            LightDir = new Vector3(0.58f, 0.65f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 3.2f,
            HeightStrength = 0.18f
        };

        // Clamped warm lantern & coastal lighthouse masonry palette (zero clipped-white pixels!)
        public static readonly TriToneSpec LighthouseMasonry = new TriToneSpec
        {
            Top = Hex("#707D8F"),
            LitSide = Hex("#566376"),
            DarkSide = Hex("#2C374A"),
            BottomTint = Hex("#222B3B"),
            LightDir = new Vector3(-0.35f, 0.68f, 0.64f).normalized,
            HeightMin = -2f,
            HeightMax = 28f,
            HeightStrength = 0.32f
        };

        public static readonly Color LighthouseLanternAmber = Hex("#D6A04C"); // Clamped <= 0.84 luma
        public static readonly Color FinaleStarDustColor = new Color(1.00f, 0.94f, 0.74f, 0.95f);

        public static readonly Color GiantTwilightDust = new Color(0.96f, 0.84f, 0.62f, 0.54f);
        public static readonly Color GiantLampShadow = new Color(0.08f, 0.09f, 0.14f, 0.36f);

        // Cross-Vignette Accent Palettes (keeps 60/30/10 restraint)
        public static readonly SkyFogSpec BacksideGoldenStageSky = new SkyFogSpec
        {
            Zenith = Hex("#292536"),
            MidSky = Hex("#5C4646"),
            Horizon = Hex("#D69B66"),
            GroundFog = Hex("#473938"),
            SunColor = Hex("#F5C982"),
            SunDir = new Vector3(-0.32f, 0.58f, 0.75f).normalized,
            SunSize = 0.012f,
            HorizonGlow = 0.78f,
            FogStart = 7f,
            FogDensity = 0.022f
        };

        public static readonly Color VignetteCloudMirror = new Color(0.84f, 0.80f, 0.74f, 0.28f);
        public static readonly Color VignetteBlueprintGlow = new Color(0.84f, 0.38f, 0.94f, 0.56f);
        public static readonly Color VignetteCrystalPrism = new Color(0.68f, 0.48f, 0.92f, 0.66f);
        public static readonly Color VignetteStageGoldSpot = new Color(0.95f, 0.76f, 0.44f, 0.24f);
        public static readonly Color VignetteMonitorGlass = new Color(0.11f, 0.15f, 0.24f, 0.72f);

        // ---- WORLD 1: COLOSSUS CITY ----
        public static readonly SkyFogSpec CitySky = new SkyFogSpec
        {
            Zenith = Hex("#3D546E"),
            MidSky = Hex("#6F879E"),
            Horizon = Hex("#C9BFB2"),
            GroundFog = Hex("#8B95A1"),
            SunColor = Hex("#E9D7B8"),
            SunDir = new Vector3(0.28f, 0.32f, 0.90f).normalized,
            SunSize = 0.008f,
            HorizonGlow = 0.74f,
            FogStart = 18f,
            FogDensity = 0.0066f
        };

        public static readonly TriToneSpec CityNear = new TriToneSpec
        {
            Top = Hex("#D8CFC2"),
            LitSide = Hex("#B9B0A4"),
            DarkSide = Hex("#49586B"),
            BottomTint = Hex("#3D4B5E"),
            LightDir = new Vector3(0.42f, 0.66f, 0.62f).normalized,
            HeightMin = -20f,
            HeightMax = 75f,
            HeightStrength = 0.30f
        };

        public static readonly TriToneSpec CityMid = new TriToneSpec
        {
            Top = Hex("#BDB9B4"),
            LitSide = Hex("#979FA8"),
            DarkSide = Hex("#485A70"),
            BottomTint = Hex("#46586D"),
            LightDir = new Vector3(0.42f, 0.66f, 0.62f).normalized,
            HeightMin = -20f,
            HeightMax = 80f,
            HeightStrength = 0.36f
        };

        public static readonly TriToneSpec CityFar = new TriToneSpec
        {
            Top = Hex("#A9B1BA"),
            LitSide = Hex("#8B99A8"),
            DarkSide = Hex("#586A80"),
            BottomTint = Hex("#6A7A8C"),
            LightDir = new Vector3(0.42f, 0.66f, 0.62f).normalized,
            HeightMin = -25f,
            HeightMax = 110f,
            HeightStrength = 0.40f
        };

        public static readonly TriToneSpec CityPedestal = new TriToneSpec
        {
            Top = Hex("#D8CFC2"),
            LitSide = Hex("#BEB3A3"),
            DarkSide = Hex("#525E6E"),
            BottomTint = Hex("#424C59"),
            LightDir = new Vector3(0.42f, 0.66f, 0.62f).normalized,
            HeightMin = 0f,
            HeightMax = 1.6f,
            HeightStrength = 0.22f
        };

        // Luminous carved warm alabaster hand (#F4ECE2 lit / #AB9E94 shadow / #FFF8EE ivory Fresnel rim)
        public static readonly Color SkyHandBase = new Color(0.957f, 0.925f, 0.886f, 0.92f);
        public static readonly Color SkyHandShadow = Hex("#AB9E94");
        public static readonly Color SkyHandRim = Hex("#FFF8EE");

        // ---- WORLD 2: STILL SEA ----
        public static readonly SkyFogSpec SeaSky = new SkyFogSpec
        {
            Zenith = Hex("#222C42"),
            MidSky = Hex("#2D3D57"),
            Horizon = Hex("#4B5D75"),
            GroundFog = Hex("#242E43"),
            SunColor = Hex("#D8CEB6"), // Soft luminous pearl (clamped well below pure white!)
            // World2_StillSea faces -50 deg yaw; -31 deg yaw & +25.8 deg elev floats cleanly ABOVE the far basalt arch lintel (20.3 deg)
            SunDir = new Vector3(-0.464f, 0.435f, 0.771f).normalized,
            SunSize = 0.0020f, // Soft atmospheric pearl moon
            HorizonGlow = 0.34f,
            FogStart = 18f,
            FogDensity = 0.0092f
        };

        public static readonly TriToneSpec SeaBasalt = new TriToneSpec
        {
            Top = Hex("#586578"),
            LitSide = Hex("#414E61"),
            DarkSide = Hex("#2A3447"),
            BottomTint = Hex("#252E40"),
            LightDir = new Vector3(-0.24f, 0.72f, 0.65f).normalized,
            HeightMin = -1.0f,
            HeightMax = 4.0f,
            HeightStrength = 0.28f
        };

        public static readonly Color SeaDeepWater = Hex("#243146");
        public static readonly Color SeaWaveCrest = Hex("#607692");
        public static readonly Color SeaMirrorTint = Hex("#20293E");
        public static readonly Color SeaStarTint = new Color(0.94f, 0.91f, 0.82f, 1.0f);
        public static readonly Color SeaGoldPath = Hex("#DFAA54");

        // ---- WORLD 3: THE BACKSIDE ----
        public static readonly SkyFogSpec BacksideSky = new SkyFogSpec
        {
            Zenith = Hex("#4B525E"),
            MidSky = Hex("#6C737E"),
            Horizon = Hex("#979CA3"),
            GroundFog = Hex("#636973"),
            SunColor = Hex("#C9C7C2"),
            SunDir = new Vector3(-0.45f, 0.65f, -0.61f).normalized,
            SunSize = 0.008f,
            HorizonGlow = 0.28f,
            FogStart = 8f,
            FogDensity = 0.020f
        };

        public static readonly TriToneSpec BacksideNoteSlab = new TriToneSpec
        {
            Top = Hex("#E3DAAB"),
            LitSide = Hex("#D6CA96"),
            DarkSide = Hex("#7C7A68"),
            BottomTint = Hex("#6E6D5E"),
            LightDir = new Vector3(-0.4f, 0.7f, -0.58f).normalized,
            HeightMin = 0f,
            HeightMax = 3.5f,
            HeightStrength = 0.16f
        };

        public static readonly TriToneSpec BacksidePlywood = new TriToneSpec
        {
            Top = Hex("#B8A589"),       // Raw studio theatre-flat plywood back
            LitSide = Hex("#A49176"),
            DarkSide = Hex("#625C57"),
            BottomTint = Hex("#524E4B"),
            LightDir = new Vector3(-0.4f, 0.7f, -0.58f).normalized,
            HeightMin = 0f,
            HeightMax = 3.5f,
            HeightStrength = 0.22f
        };

        public static readonly TriToneSpec BacksideBracePine = new TriToneSpec
        {
            Top = Hex("#9B866C"),
            LitSide = Hex("#847058"),
            DarkSide = Hex("#4F4A47"),
            BottomTint = Hex("#44403E"),
            LightDir = new Vector3(-0.4f, 0.7f, -0.58f).normalized,
            HeightMin = 0f,
            HeightMax = 3.5f,
            HeightStrength = 0.24f
        };

        public static readonly Color BacksideMagentaAccent = Hex("#D946EF");
        public static readonly Color BacksideWireStrut = Hex("#474E5B");
        public static readonly Color GizmoRed = Hex("#C95252");
        public static readonly Color GizmoGreen = Hex("#4EA66B");
        public static readonly Color GizmoBlue = Hex("#4C7CC4");

        // ---- FINALE: COLOSSAL 1:20 BOOKSHELF (Desaturated ~25% + Warm Haze so Attic Pops!) ----
        public static readonly TriToneSpec GiantShelfOak = new TriToneSpec
        {
            Top = Hex("#9E826A"),       // Muted warm oak (-25% sat)
            LitSide = Hex("#856D59"),
            DarkSide = Hex("#4D515C"),
            BottomTint = Hex("#434752"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = -4f,
            HeightMax = 28f,
            HeightStrength = 0.22f
        };

        public static readonly TriToneSpec GiantBookTeal = new TriToneSpec
        {
            Top = Hex("#6E8285"),       // Muted sage-teal (-25% sat)
            LitSide = Hex("#5C7074"),
            DarkSide = Hex("#3A464F"),
            BottomTint = Hex("#343F47"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 24f,
            HeightStrength = 0.22f
        };

        public static readonly TriToneSpec GiantBookTerracotta = new TriToneSpec
        {
            Top = Hex("#A4796B"),       // Muted dusty terracotta (-25% sat)
            LitSide = Hex("#8E665A"),
            DarkSide = Hex("#54464C"),
            BottomTint = Hex("#493E44"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 24f,
            HeightStrength = 0.22f
        };

        public static readonly TriToneSpec GiantBookNavy = new TriToneSpec
        {
            Top = Hex("#616E80"),       // Muted slate navy (-25% sat)
            LitSide = Hex("#4E5B6E"),
            DarkSide = Hex("#353D4B"),
            BottomTint = Hex("#2F3643"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 24f,
            HeightStrength = 0.22f
        };

        public static readonly TriToneSpec GiantBookOchre = new TriToneSpec
        {
            Top = Hex("#B09973"),       // Muted ochre linen (-25% sat)
            LitSide = Hex("#998462"),
            DarkSide = Hex("#5A534D"),
            BottomTint = Hex("#4E4844"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 24f,
            HeightStrength = 0.22f
        };

        public static readonly TriToneSpec GiantBookPages = new TriToneSpec
        {
            Top = Hex("#D6CEC0"),
            LitSide = Hex("#C6BCAE"),
            DarkSide = Hex("#757370"),
            BottomTint = Hex("#666563"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = 0f,
            HeightMax = 24f,
            HeightStrength = 0.16f
        };

        public static readonly TriToneSpec GiantPencilBody = new TriToneSpec
        {
            Top = Hex("#C7A55E"),       // Muted yellow-ochre drafting pencil
            LitSide = Hex("#B08F4D"),
            DarkSide = Hex("#615648"),
            BottomTint = Hex("#52493F"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = -1f,
            HeightMax = 4f,
            HeightStrength = 0.16f
        };

        public static readonly TriToneSpec GiantPencilWood = new TriToneSpec
        {
            Top = Hex("#D1BFA2"),
            LitSide = Hex("#BFA98B"),
            DarkSide = Hex("#6B645C"),
            BottomTint = Hex("#5D5751"),
            LightDir = new Vector3(0.55f, 0.68f, -0.49f).normalized,
            HeightMin = -1f,
            HeightMax = 4f,
            HeightStrength = 0.16f
        };

        public static void ApplySkyFogToMaterial(Material mat, SkyFogSpec sky)
        {
            if (mat == null) return;
            mat.SetColor("_ZenithColor", sky.Zenith);
            mat.SetColor("_MidSkyColor", sky.MidSky);
            mat.SetColor("_HorizonColor", sky.Horizon);
            mat.SetColor("_GroundFogColor", sky.GroundFog);
            mat.SetColor("_SunColor", sky.SunColor);
            mat.SetVector("_SunDir", new Vector4(sky.SunDir.x, sky.SunDir.y, sky.SunDir.z, 0f));
            mat.SetFloat("_SunSize", sky.SunSize);
            mat.SetFloat("_HorizonGlow", sky.HorizonGlow);
            if (mat.HasProperty("_FogStart")) mat.SetFloat("_FogStart", sky.FogStart);
            if (mat.HasProperty("_FogDensity")) mat.SetFloat("_FogDensity", sky.FogDensity);
        }

        public static void ApplyTriToneToMaterial(Material mat, TriToneSpec tri, SkyFogSpec sky, Color emission, float emissionStrength)
        {
            if (mat == null) return;
            mat.SetColor("_TopColor", tri.Top);
            mat.SetColor("_LitSideColor", tri.LitSide);
            mat.SetColor("_DarkSideColor", tri.DarkSide);
            mat.SetColor("_BottomTint", tri.BottomTint);
            mat.SetVector("_LightDir", new Vector4(tri.LightDir.x, tri.LightDir.y, tri.LightDir.z, 0f));
            mat.SetFloat("_HeightMin", tri.HeightMin);
            mat.SetFloat("_HeightMax", tri.HeightMax);
            mat.SetFloat("_HeightGradientStrength", tri.HeightStrength);
            mat.SetFloat("_AOStrength", 1.0f);
            mat.SetColor("_EmissionColor", emission);
            mat.SetFloat("_EmissionStrength", emissionStrength);
            ApplySkyFogToMaterial(mat, sky);
        }
    }
}
