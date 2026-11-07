using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clarity.Core
{
    public sealed class CrosshairSettings
    {
        public bool HideNative = true;
        public double HideRadius = 10;
        public bool Show = true;
        public string Image = CrosshairManager.DefaultImage;
        public double Scale = 1;
        public double Opacity = 1;
        public double OffsetX, OffsetY;
        public Hotkey Toggle;

        const string S = "Crosshair";

        public static CrosshairSettings Load()
        {
            var i = Env.Settings;
            var d = new CrosshairSettings();
            return new CrosshairSettings
            {
                HideNative = i.GetBool(S, "HideNative", d.HideNative),
                HideRadius = i.GetDouble(S, "HideRadius", d.HideRadius),
                Show = i.GetBool(S, "Show", d.Show),
                Image = i.Get(S, "Image", d.Image),
                Scale = i.GetDouble(S, "Scale", d.Scale),
                Opacity = i.GetDouble(S, "Opacity", d.Opacity),
                OffsetX = i.GetDouble(S, "OffsetX"),
                OffsetY = i.GetDouble(S, "OffsetY"),
                Toggle = Hotkey.Parse(i.Get(S, "Toggle", "0,0,0,0")),
            };
        }

        public void Save()
        {
            var i = Env.Settings;
            i.Set(S, "HideNative", HideNative ? "1" : "0");
            i.Set(S, "HideRadius", Ini.Inv(HideRadius));
            i.Set(S, "Show", Show ? "1" : "0");
            i.Set(S, "Image", Image ?? "");
            i.Set(S, "Scale", Ini.Inv(Scale));
            i.Set(S, "Opacity", Ini.Inv(Opacity));
            i.Set(S, "OffsetX", Ini.Inv(OffsetX));
            i.Set(S, "OffsetY", Ini.Inv(OffsetY));
            i.Set(S, "Toggle", Toggle.ToReShade());
            i.Save();
        }
    }

    /// <summary>
    /// The crosshair feature: a generated ReShade effect that hides GTA's native reticle and
    /// draws a PNG crosshair. It's added to every preset so it survives preset switching.
    /// </summary>
    public static class CrosshairManager
    {
        public const string EffectFile = "ClarityCrosshair.fx";
        public const string Technique = "ClarityCrosshair@ClarityCrosshair.fx";
        const string TextureFile = "ClarityCrosshair.png";

        public static readonly string Dir = Path.Combine(Env.DataDir, "Crosshairs");
        public static string EffectPath => Path.Combine(Env.ShadersDir, "Clarity", EffectFile);
        public static string TexturePath => Path.Combine(Env.TexturesDir, TextureFile);

        // ---------- crosshair images ----------

        // Built-in crosshairs (assets\crosshairs, embedded in the exe), in display order.
        static readonly string[] Defaults =
        {
            "Plus Gap.png", "Plus Gap Dot.png", "Plus.png", "Plus Small.png", "Plus Wide.png",
            "Dot.png", "Dot Small.png", "Dot Round.png", "Green Dot.png", "Cyan Plus Gap.png",
            "T.png", "T Dot.png", "X.png", "X Gap.png", "Circle.png",
            "Circle Dot.png", "Circle Plus.png", "Square Dot.png", "Diamond.png", "Chevron.png",
        };
        public const string DefaultImage = "Plus Gap.png";

        public static bool IsDefault(string fileName) => Defaults.Contains(fileName, StringComparer.OrdinalIgnoreCase);

        public static IEnumerable<string> All()
        {
            Directory.CreateDirectory(Dir);
            var files = Directory.GetFiles(Dir, "*.png");
            // Defaults first, in a fixed order, then the user's own.
            return files.Where(f => IsDefault(Path.GetFileName(f)))
                        .OrderBy(f => Array.FindIndex(Defaults, d => d.Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase)))
                        .Concat(files.Where(f => !IsDefault(Path.GetFileName(f))).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>Copies a user image into the crosshair folder as a clean 32-bit PNG.</summary>
        public static string AddUserImage(string file)
        {
            BitmapSource bmp;
            try { bmp = LoadBitmap(file); }
            catch { throw new UserError(Path.GetFileName(file) + " isn't an image Clarity can read."); }
            if (bmp.PixelWidth > 512 || bmp.PixelHeight > 512)
            {
                double k = 512.0 / Math.Max(bmp.PixelWidth, bmp.PixelHeight);
                bmp = new TransformedBitmap(bmp, new ScaleTransform(k, k));
            }
            Directory.CreateDirectory(Dir);
            var dest = Env.Unique(Dir, Env.SafeName(Path.GetFileNameWithoutExtension(file)) + ".png");
            SavePng(bmp, dest);
            return dest;
        }

        public static void RemoveUserImage(string path)
        {
            if (IsDefault(Path.GetFileName(path))) throw new UserError("Built-in crosshairs can't be removed.");
            File.Delete(path);
        }

        public static BitmapSource LoadBitmap(string file)
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;       // don't keep the file locked
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bi.UriSource = new Uri(Path.GetFullPath(file));
            bi.EndInit();
            bi.Freeze();
            return bi;
        }

        static void SavePng(BitmapSource bmp, string path)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0)));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var fs = File.Create(path)) enc.Save(fs);
        }

        /// <summary>Copies the built-in crosshairs (embedded in Clarity.exe) into the crosshair folder if missing.</summary>
        public static void EnsureDefaults()
        {
            Directory.CreateDirectory(Dir);
            var asm = typeof(CrosshairManager).Assembly;
            foreach (var name in Defaults)
            {
                var path = Path.Combine(Dir, name);
                if (File.Exists(path)) continue;
                using (var s = asm.GetManifestResourceStream("crosshairs/" + name))
                {
                    if (s == null) continue;
                    using (var o = File.Create(path)) s.CopyTo(o);
                }
            }
        }

        // ---------- applying to the game ----------

        /// <summary>Writes the effect + texture and adds the crosshair to every preset.</summary>
        public static void Apply(CrosshairSettings s)
        {
            if (Env.FiveMApp == null) throw new UserError("Set your FiveM folder on the Home page first.");
            if (ReShadeManager.InstalledVersion() == null) throw new UserError("Install ReShade on the Home page first. The crosshair runs inside ReShade.");

            s.Save();
            int w = 1, h = 1;
            var img = string.IsNullOrEmpty(s.Image) ? null : Path.Combine(Dir, s.Image);
            if (img != null && File.Exists(img))
            {
                var bmp = LoadBitmap(img);
                w = bmp.PixelWidth; h = bmp.PixelHeight;
                SavePng(bmp, TexturePath);
            }
            else
            {
                // Shader still needs a texture to compile; use a single transparent pixel.
                var empty = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
                SavePng(empty, TexturePath);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(EffectPath));
            File.WriteAllText(EffectPath, Shader(w, h), new UTF8Encoding(false));
            ReShadeManager.EnsureConfig();

            Directory.CreateDirectory(PresetManager.Dir);
            foreach (var p in Directory.GetFiles(PresetManager.Dir, "*.ini")) InjectInto(p, s);
            var active = ReShadeManager.ActivePreset();
            if (active != null && File.Exists(active)) InjectInto(active, s);
        }

        public static void InjectInto(string presetPath) => InjectInto(presetPath, CrosshairSettings.Load());

        /// <summary>Adds (or removes) Clarity's crosshair technique and its values in one preset.</summary>
        public static void InjectInto(string presetPath, CrosshairSettings s)
        {
            var ini = new Ini(presetPath);
            bool on = s.HideNative || s.Show;

            var techs = Ini.List(ini.Get("", "Techniques"));
            techs.RemoveAll(t => t.Equals(Technique, StringComparison.OrdinalIgnoreCase));
            if (on) techs.Add(Technique); // last = drawn on top of every other effect
            ini.Set("", "Techniques", string.Join(",", techs));

            var sorting = ini.Get("", "TechniqueSorting");
            var sort = sorting == null ? new List<string>(techs) : Ini.List(sorting);
            sort.RemoveAll(t => t.Equals(Technique, StringComparison.OrdinalIgnoreCase));
            sort.Add(Technique);
            ini.Set("", "TechniqueSorting", string.Join(",", sort));

            var keyName = "Key" + Technique;
            if (s.Toggle.IsEmpty) ini.Remove("", keyName); else ini.Set("", keyName, s.Toggle.ToReShade());

            const string sec = EffectFile;
            ini.Set(sec, "HideNative", s.HideNative ? "1" : "0");
            ini.Set(sec, "HideRadius", Ini.Inv(s.HideRadius));
            ini.Set(sec, "ShowCrosshair", s.Show ? "1" : "0");
            ini.Set(sec, "Scale", Ini.Inv(s.Scale));
            ini.Set(sec, "Opacity", Ini.Inv(s.Opacity));
            ini.Set(sec, "Offset", Ini.Inv(s.OffsetX) + "," + Ini.Inv(s.OffsetY));
            ini.Save();
        }

        static string Shader(int w, int h) => $@"// ClarityCrosshair.fx - generated by the Clarity app. Clarity rewrites this file; edit settings in Clarity.
// 1) Hides GTA's native reticle by rebuilding the centre of the screen from the pixels around it.
// 2) Draws the PNG crosshair chosen in Clarity on top.

#define CLARITY_XH_W {w}
#define CLARITY_XH_H {h}

uniform bool HideNative < ui_label = ""Hide GTA crosshair""; > = true;
uniform float HideRadius < ui_type = ""slider""; ui_min = 1.0; ui_max = 60.0; ui_step = 1.0; ui_label = ""Hide radius (px)""; > = 10.0;
uniform bool ShowCrosshair < ui_label = ""Show Clarity crosshair""; > = true;
uniform float Scale < ui_type = ""slider""; ui_min = 0.25; ui_max = 4.0; ui_step = 0.05; ui_label = ""Crosshair size""; > = 1.0;
uniform float Opacity < ui_type = ""slider""; ui_min = 0.0; ui_max = 1.0; ui_label = ""Crosshair opacity""; > = 1.0;
uniform float2 Offset < ui_type = ""drag""; ui_min = -300.0; ui_max = 300.0; ui_step = 1.0; ui_label = ""Crosshair offset (px)""; > = float2(0.0, 0.0);

texture ClarityBackBufferTex : COLOR;
sampler ClarityBackBuffer {{ Texture = ClarityBackBufferTex; }};

texture ClarityXhairTex < source = ""ClarityCrosshair.png""; > {{ Width = CLARITY_XH_W; Height = CLARITY_XH_H; Format = RGBA8; }};
sampler ClarityXhair {{ Texture = ClarityXhairTex; AddressU = CLAMP; AddressV = CLAMP; MagFilter = POINT; MinFilter = LINEAR; }};

void ClarityVS(in uint id : SV_VertexID, out float4 pos : SV_Position, out float2 uv : TEXCOORD)
{{
    uv.x = (id == 2) ? 2.0 : 0.0;
    uv.y = (id == 1) ? 2.0 : 0.0;
    pos = float4(uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
}}

float4 ClarityPS(float4 vpos : SV_Position, float2 uv : TEXCOORD) : SV_Target
{{
    const float2 screen = float2(BUFFER_WIDTH, BUFFER_HEIGHT);
    const float2 center = floor(screen * 0.5);
    float3 color = tex2D(ClarityBackBuffer, uv).rgb;

    if (HideNative)
    {{
        float r = length(vpos.xy - center);
        float edge = HideRadius + 1.5;
        if (r < edge)
        {{
            // Fill the disc from a ring just outside it, weighting the closest ring pixels most.
            float ring = HideRadius + 2.5;
            float3 acc = 0.0;
            float wsum = 0.0;
            [unroll] for (int i = 0; i < 32; i++)
            {{
                float a = i * (6.2831853 / 32.0);
                float2 p = center + float2(cos(a), sin(a)) * ring;
                float2 dp = p - vpos.xy;
                float w = 1.0 / (dot(dp, dp) + 1.0);
                w *= w;
                acc += tex2Dlod(ClarityBackBuffer, float4(p / screen, 0.0, 0.0)).rgb * w;
                wsum += w;
            }}
            color = lerp(color, acc / wsum, saturate((edge - r) / 1.5));
        }}
    }}

    if (ShowCrosshair)
    {{
        float2 size = float2(CLARITY_XH_W, CLARITY_XH_H) * Scale;
        float2 origin = floor(center + Offset - size * 0.5 + 0.5); // snap to whole pixels = crisp at 1x
        float2 t = (vpos.xy - origin) / size;
        if (all(t >= 0.0) && all(t < 1.0))
        {{
            float4 x = tex2Dlod(ClarityXhair, float4(t, 0.0, 0.0));
            color = lerp(color, x.rgb, x.a * Opacity);
        }}
    }}

    return float4(color, 1.0);
}}

technique ClarityCrosshair < ui_label = ""Clarity Crosshair""; ui_tooltip = ""Hides GTA's crosshair and draws yours. Managed by the Clarity app.""; >
{{
    pass
    {{
        VertexShader = ClarityVS;
        PixelShader = ClarityPS;
    }}
}}
";
    }
}
