// Build a distribution copy without the local-install-only intro. Never modify shared NuGet files.
using Mono.Cecil;

string[] excluded = ["osu.Game.Resources.Tracks.triangles.osz", "osu.Game.Resources.Samples.Intro.seeya.mp3"];
if (args.Length != 2 || File.Exists(args[1]))
    throw new ArgumentException("Expected source DLL and a new destination DLL.");

using var module = ModuleDefinition.ReadModule(args[0]);
if (module.Assembly.Name.HasPublicKey || module.Name != "osu.Game.Resources.dll")
    throw new InvalidDataException("Unexpected resource assembly.");

foreach (string resource in excluded)
    module.Resources.Remove(module.Resources.Single(r => r.Name == resource));
module.Write(args[1]);
using var check = ModuleDefinition.ReadModule(args[1]);
if (check.Resources.Any(r => excluded.Contains(r.Name)) || check.Resources.Count != module.Resources.Count)
    throw new InvalidDataException("Resource exclusion failed.");
