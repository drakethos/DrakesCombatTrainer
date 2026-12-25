#!/bin/bash
# dump.sh <dir>: reads the installed game (through Drake's Asset Forge) and writes what the build needs to look at:
# Player.json (the player mesh, to fit the hair to its head) and <dir>/tex/*.png (textures for the preview).
# Game content: keep it in a temp folder, never commit or ship it.
O=$(realpath -m "$1"); mkdir -p "$O/tex" "$O/tool"; A=$(realpath "$(dirname "$0")/../../../DrakesAssetForge/Forge/App/bin/Debug/net8.0"); cd "$O/tool"
R=""; for d in DrakesForge.Valheim DrakesForge.Format AssetsTools.NET AssetsTools.NET.Texture AssetsTools.NET.MonoCecil Mono.Cecil StbImageSharp StbImageWriteSharp AssetRipper.TextureDecoder; do [ -f "$A/$d.dll" ] && R="$R<Reference Include=\"$A/$d.dll\" />"; done
echo "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><AssemblyName>Forge.Probe</AssemblyName></PropertyGroup><ItemGroup>$R</ItemGroup></Project>" > Forge.Probe.csproj
cat > Program.cs <<'EOF'
using System.Numerics; using System.Text.Json; using DrakesForge.Valheim;
var install = ValheimInstall.TryOpen(Environment.GetEnvironmentVariable("VALHEIM") ?? "/home/derrick/.steam/debian-installation/steamapps/common/Valheim");
var cat = VanillaCatalog.Load(install); using var s = new AssetSession(cat); var seen = new HashSet<string>();
float[] M(Matrix4x4 m) => new[]{m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44};
foreach (var name in new[]{"Player","THSwordKrom","ArmorPaddedCuirass","ArmorIronChest","ArmorWolfChest","JuteRed","Beard10"}) {
  var i = PrefabReader.Inspect(s, cat.ByName[name]);
  foreach (var m in i.Renderers.SelectMany(r => r.Materials).Concat(i.ArmorMaterial != null ? new[]{i.ArmorMaterial} : Array.Empty<MaterialInfo>())) {
    if (!seen.Add(m.Name)) continue;
    foreach (var t in PreviewLoader.LoadTextures(s, m, 2048)) if (t.Key.Contains("Main")) File.WriteAllBytes(Path.Combine(args[0], "tex", name + "." + m.Name.Replace(" ", "_") + t.Key + ".png"), PngWriter.Encode(t.Value));
    if (name == "Player") Console.WriteLine($"{m.Name} | {m.Shader} | {string.Join(" ", m.Textures.Select(t => t.Key + "=" + t.Value))}");
  }
  if (name != "Player") continue;
  var rs = new List<object>();
  foreach (var r in i.Renderers) { if (r.Mesh == null) continue; var d = MeshDecoder.Decode(s, r.Mesh); Console.WriteLine($"{r.Path} {r.MeshName} mats={string.Join(";", r.Materials.Select(m => m.Name))}");
    rs.Add(new { path = r.Path, bones = r.Bones, toRoot = M(r.ToRoot), mesh = new { pos = d.Positions.SelectMany(p => new[]{p.X,p.Y,p.Z}), uv = d.Uvs.SelectMany(p => new[]{p.X,p.Y}), joints = d.Joints, weights = d.Weights, bind = d.BindPoses.Select(M), subs = d.SubMeshes.Select(x => x.Indices.Select(k => k + x.BaseVertex)) } }); }
  File.WriteAllText(Path.Combine(args[0], "Player.json"), JsonSerializer.Serialize(new { renderers = rs }));
}
EOF
export PATH=$HOME/.dotnet:$PATH; dotnet run -- "$O"
