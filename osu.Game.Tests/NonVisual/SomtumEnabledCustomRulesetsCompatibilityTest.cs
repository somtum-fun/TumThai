// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.Containers;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.Containers;
using osu.Game.IO;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Resources;
using osuTK;
using Somtum.Plara;

namespace osu.Game.Tests.NonVisual
{
    /// <summary>
    /// Pre-production compatibility audit for every custom ruleset currently enabled on Somtum.
    /// Fetches the live enabled custom rulesets manifest (defaulting to <c>https://osu.somtum.fun</c>, overridable via
    /// <c>SOMTUM_CUSTOM_RULESETS_URL</c> or <c>SOMTUM_CUSTOM_RULESETS_JSON</c>), caches each pinned DLL by SHA-256,
    /// loads all of them through <see cref="RealmRulesetStore"/>, JIT-links every concrete method against this build's
    /// <c>osu.Game</c> and <c>osu.Framework</c>, and exercises icons, mods, config, settings UI, beatmap conversion,
    /// difficulty/performance calculation, Pla-ra pp, <c>DrawableRuleset</c>, <c>HealthProcessor</c> NoFail, and replay
    /// recording — reporting all failing rulesets together before production release.
    /// </summary>
    [TestFixture]
    public class SomtumEnabledCustomRulesetsCompatibilityTest
    {
        private static readonly HttpClient http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(60),
            DefaultRequestHeaders =
            {
                { @"User-Agent", @"TumThai-PreProdRulesetAudit/1.0" },
            },
        };

        private static readonly Regex initial_data_regex = new Regex(
            @"id=""json-user""[^>]*>(.*?)</script>|data-initial-data=""([^""]+)""",
            RegexOptions.Singleline | RegexOptions.Compiled);

        [Test]
        public async Task TestAllSomtumEnabledCustomRulesetsLoadAndRunCleanly()
        {
            string cacheRoot = Environment.GetEnvironmentVariable(@"SOMTUM_CUSTOM_RULESETS_CACHE_DIR")
                               ?? Path.Combine(Path.GetTempPath(), @"somtum-custom-rulesets-audit-cache");
            Directory.CreateDirectory(cacheRoot);

            List<APISomtumCustomRuleset> entries = await fetchEnabledRulesetsAsync(cacheRoot);
            Assert.That(entries, Is.Not.Empty, @"Expected at least one enabled custom ruleset from Somtum.");

            TestContext.Out.WriteLine($@"Auditing {entries.Count} Somtum-enabled custom rulesets ({RuntimeInformationSummary()})...");

            var failures = new List<string>();
            var dllPathsByAssembly = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 1. Download (or reuse SHA-256-verified cached file) for every enabled custom ruleset.
            foreach (var entry in entries)
            {
                try
                {
                    string dllPath = await ensureCachedRulesetDllAsync(cacheRoot, entry);
                    dllPathsByAssembly[entry.Assembly] = dllPath;
                }
                catch (Exception ex)
                {
                    failures.Add($@"[{entry.Slug} ({entry.Assembly}@{entry.Version})] download/verify failed: {formatException(ex)}");
                }
            }

            string tempStorageDir = Path.Combine(Path.GetTempPath(), $@"somtum-rulesets-audit-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path.Combine(tempStorageDir, @"rulesets"));

            try
            {
                foreach (var (assemblyName, cachedDll) in dllPathsByAssembly)
                {
                    string fileName = assemblyName.EndsWith(@".dll", StringComparison.OrdinalIgnoreCase)
                        ? assemblyName
                        : assemblyName + @".dll";
                    File.Copy(cachedDll, Path.Combine(tempStorageDir, @"rulesets", fileName), overwrite: true);
                }

                RulesetStore.FailedAssemblies.Clear();

                var storage = new NativeStorage(tempStorageDir);
                using var realm = new RealmAccess(storage, @"client.realm");
                var settingsStore = new SettingsStore(realm);
                using var rulesetStore = new RealmRulesetStore(realm, storage);

                Beatmap sampleOsuBeatmap = decodeSampleBeatmap();
                var workingBeatmap = new TestWorkingBeatmap(sampleOsuBeatmap);

                foreach (var entry in entries.OrderBy(e => e.ID))
                {
                    if (!dllPathsByAssembly.TryGetValue(entry.Assembly, out string? cachedDll))
                        continue;

                    var rulesetFailures = auditSingleRuleset(entry, cachedDll, rulesetStore, settingsStore, workingBeatmap);

                    if (rulesetFailures.Count == 0)
                    {
                        TestContext.Out.WriteLine($@"  [PASS] #{entry.ID} {entry.Slug} ({entry.Assembly} @ {entry.Version}, ranking={entry.Ranking})");
                    }
                    else
                    {
                        TestContext.Out.WriteLine($@"  [FAIL] #{entry.ID} {entry.Slug} ({entry.Assembly} @ {entry.Version}): {rulesetFailures.Count} issue(s)");

                        foreach (string issue in rulesetFailures)
                        {
                            TestContext.Out.WriteLine($@"         - {issue}");
                            failures.Add($@"[{entry.Slug} ({entry.Assembly}@{entry.Version})] {issue}");
                        }
                    }
                }
            }
            finally
            {
                RulesetStore.FailedAssemblies.Clear();

                if (Directory.Exists(tempStorageDir))
                {
                    try
                    {
                        Directory.Delete(tempStorageDir, recursive: true);
                    }
                    catch
                    {
                        // best-effort temp cleanup
                    }
                }
            }

            if (failures.Count > 0)
            {
                Assert.Fail($@"{failures.Count} compatibility failure(s) across Somtum-enabled custom rulesets:{Environment.NewLine}"
                            + string.Join(Environment.NewLine, failures.Select(f => @"  • " + f)));
            }
        }

        private static List<string> auditSingleRuleset(
            APISomtumCustomRuleset entry,
            string cachedDll,
            RealmRulesetStore rulesetStore,
            SettingsStore settingsStore,
            TestWorkingBeatmap workingBeatmap)
        {
            var issues = new List<string>();

            if (RulesetStore.FailedAssemblies.ContainsKey(entry.Assembly))
                issues.Add(@"RealmRulesetStore marked assembly in RulesetStore.FailedAssemblies during startup load.");

            Assembly? loadedAssembly = AppDomain.CurrentDomain.GetAssemblies()
                                                .FirstOrDefault(a => string.Equals(a.GetName().Name, entry.Assembly, StringComparison.OrdinalIgnoreCase));

            if (loadedAssembly == null)
            {
                try
                {
                    loadedAssembly = Assembly.LoadFrom(cachedDll);
                }
                catch (Exception ex)
                {
                    issues.Add($@"Assembly.LoadFrom failed: {formatException(ex)}");
                    return issues;
                }
            }

            // Stage 1: Exported/defined types & JIT method link audit against current osu.Game + osu.Framework.
            Type[] allTypes;

            try
            {
                allTypes = loadedAssembly.GetTypes();
            }
            catch (ReflectionTypeLoadException rtle)
            {
                string loaderDetails = string.Join(@"; ", rtle.LoaderExceptions.Where(e => e != null).Select(e => formatException(e!)).Distinct());
                issues.Add($@"GetTypes() ReflectionTypeLoadException: {loaderDetails}");
                allTypes = rtle.Types.Where(t => t != null).Cast<Type>().ToArray();
            }
            catch (Exception ex)
            {
                issues.Add($@"GetTypes() failed: {formatException(ex)}");
                return issues;
            }

            const BindingFlags declared_all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

            foreach (var type in allTypes)
            {
                if (type.ContainsGenericParameters)
                    continue;

                MethodBase[] methods;

                try
                {
                    methods = type.GetMethods(declared_all).Cast<MethodBase>()
                                  .Concat(type.GetConstructors(declared_all))
                                  .ToArray();
                }
                catch (Exception ex)
                {
                    issues.Add($@"Member enumeration on {type.FullName} failed: {formatException(ex)}");
                    continue;
                }

                foreach (var method in methods)
                {
                    if (method.IsAbstract || method.ContainsGenericParameters || (method.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0)
                        continue;

                    if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0)
                        continue;

                    try
                    {
                        RuntimeHelpers.PrepareMethod(method.MethodHandle);
                    }
                    catch (Exception ex)
                    {
                        issues.Add($@"JIT link failed in {type.FullName}.{method.Name}: {formatException(ex)}");
                    }
                }
            }

            // Stage 2: Resolve RulesetInfo from RealmRulesetStore and instantiate Ruleset.
            RulesetInfo? rulesetInfo = rulesetStore.AvailableRulesets.FirstOrDefault(r =>
                r.InstantiationInfo.Contains(entry.Assembly, StringComparison.OrdinalIgnoreCase));

            if (rulesetInfo == null)
            {
                issues.Add(@"Ruleset was not registered in RealmRulesetStore.AvailableRulesets.");
                return issues;
            }

            Ruleset instance;

            try
            {
                instance = rulesetInfo.CreateInstance();
            }
            catch (Exception ex)
            {
                issues.Add($@"RulesetInfo.CreateInstance() failed: {formatException(ex)}");
                return issues;
            }

            // Stage 3: Icon (including ConstrainedIconContainer sizing), Mods, Config, SettingsSubsection, Resources, KeyBindings, ReplayFrame.
            runStage(issues, @"CreateIcon + ConstrainedIconContainer", () =>
            {
                var icon = instance.CreateIcon();
                _ = new ConstrainedIconContainer
                {
                    Icon = icon,
                    Size = new Vector2(20),
                };
            });

            Mod[] allMods = Array.Empty<Mod>();
            runStage(issues, @"CreateAllMods", () =>
            {
                allMods = instance.CreateAllMods().ToArray();

                foreach (var mod in allMods)
                {
                    _ = mod.Acronym;
                    _ = mod.Name;
                    _ = mod.Description;
                    _ = mod.ExtendedIconInformation;
                    _ = mod.Type;
                    _ = mod.Icon;
                    _ = mod.GetSettingsSourceProperties().ToArray();
                }
            });

            runStage(issues, @"CreateConfig", () =>
            {
                var cfg = instance.CreateConfig(settingsStore);
                (cfg as IDisposable)?.Dispose();
            });

            runStage(issues, @"CreateSettings", () =>
            {
                _ = instance.CreateSettings();
            });

            runStage(issues, @"CreateResourceStore / KeyBindings / HitResults / ReplayFrame", () =>
            {
                _ = instance.CreateResourceStore();
                _ = instance.GetDefaultKeyBindings().ToArray();
                _ = instance.GetValidHitResults().ToArray();
                _ = instance.CreateConvertibleReplayFrame();
            });

            runStage(issues, "Custom DA", () =>
            {
                var da = allMods.Single(m => m.Acronym == "DA");
                var keys = da.GetSettingsSourceProperties().Select(pair => pair.Item2.Name);
                TestContext.Progress.WriteLine($"{entry.Slug} DA {da.GetType().Name} {string.Join(",", keys)}");
                if (PlaraProfiles.Find(entry.Assembly) is { } profile)
                    Assert.That(PlaraPerformanceCalculator.Calculate(profile, 5, 100, 1, 0, new[] { "DA" }), Is.Null);

                if (da is not CustomModDifficultyAdjust adjust)
                    return;

                var original = workingBeatmap.Beatmap.Difficulty.Clone();
                adjust.CircleSize.Value = 6.7f;
                adjust.ApproachRate.Value = 8;
                adjust.OverallDifficulty.Value = 7;
                adjust.DrainRate.Value = 3;
                string payload = JsonConvert.SerializeObject(new osu.Game.Online.API.APIMod(adjust));
                var replayMod = JsonConvert.DeserializeObject<osu.Game.Online.API.APIMod>(payload)!.ToMod(instance);
                var map = workingBeatmap.GetPlayableBeatmap(rulesetInfo, new[] { replayMod });
                Assert.That(map.Difficulty.CircleSize, Is.EqualTo(6.7).Within(0.01));
                Assert.That(map.Difficulty.ApproachRate, Is.EqualTo(8));
                Assert.That(map.Difficulty.OverallDifficulty, Is.EqualTo(7));
                Assert.That(map.Difficulty.DrainRate, Is.EqualTo(3));
                Assert.That(workingBeatmap.Beatmap.Difficulty.CircleSize, Is.EqualTo(original.CircleSize));
                Assert.That(replayMod.Ranked, Is.False);
                Assert.That(map.HitObjects.Count, Is.Positive);
                var calculator = PlaraCalculators.CreateDifficultyCalculator(instance, workingBeatmap);
                var baseStars = calculator.Calculate().StarRating;
                var adjustedStars = calculator.Calculate(new[] { replayMod }).StarRating;
                Assert.That(double.IsFinite(adjustedStars), Is.True);
                TestContext.Progress.WriteLine($"{entry.Slug} sample stars {baseStars:F3} -> {adjustedStars:F3}");
            });

            // Stage 4: Beatmap conversion, processor, DifficultyCalculator, PerformanceCalculator, and Pla-ra profile.
            IBeatmap? playable = null;
            runStage(issues, @"GetPlayableBeatmap (convert + defaults + processor)", () =>
            {
                playable = workingBeatmap.GetPlayableBeatmap(rulesetInfo, Array.Empty<Mod>());
                if (playable.HitObjects.Count == 0)
                    throw new InvalidOperationException(@"Converted playable beatmap produced 0 HitObjects.");
            });

            osu.Game.Rulesets.Difficulty.DifficultyAttributes? diffAttrs = null;
            runStage(issues, @"DifficultyCalculator.Calculate", () =>
            {
                var diffCalc = instance.CreateDifficultyCalculator(workingBeatmap);
                diffAttrs = diffCalc.Calculate();
            });

            var hitResult = instance.GetValidHitResults().FirstOrDefault();
            if (hitResult == HitResult.None)
                hitResult = HitResult.Great;

            var scoreInfo = new ScoreInfo(workingBeatmap.BeatmapInfo, rulesetInfo)
            {
                Accuracy = 0.98,
                MaxCombo = Math.Max(1, playable?.HitObjects.Count ?? 100),
                TotalScore = 950_000,
                Statistics = new Dictionary<HitResult, int>
                {
                    [hitResult] = Math.Max(1, playable?.HitObjects.Count ?? 100),
                },
                MaximumStatistics = new Dictionary<HitResult, int>
                {
                    [hitResult] = Math.Max(1, playable?.HitObjects.Count ?? 100),
                },
            };

            if (diffAttrs != null)
            {
                runStage(issues, @"PerformanceCalculator.Calculate", () =>
                {
                    var perfCalc = instance.CreatePerformanceCalculator();
                    if (perfCalc != null)
                        _ = perfCalc.Calculate(scoreInfo, diffAttrs);
                });

                if (entry.RanksByPp)
                {
                    runStage(issues, @"Pla-ra profile & pp calculation", () =>
                    {
                        var profile = PlaraProfiles.Find(entry.Assembly)
                                      ?? throw new InvalidOperationException($@"Ranked-by-pp ruleset {entry.Assembly} has no PlaraProfile.");
                        var plara = new PlaraPerformanceCalculator(instance, profile);
                        var pp = plara.Calculate(scoreInfo, diffAttrs);
                        if (double.IsNaN(pp.Total) || double.IsInfinity(pp.Total) || pp.Total < 0)
                            throw new InvalidOperationException($@"Pla-ra returned invalid pp {pp.Total}.");
                    });
                }
            }

            // Stage 5: DrawableRuleset, HealthProcessor + NoFail guard, and SetRecordTarget.
            if (playable != null)
            {
                runStage(issues, @"CreateDrawableRulesetWith + HealthProcessor(NoFail) + SetRecordTarget", () =>
                {
                    var drawableRuleset = instance.CreateDrawableRulesetWith(playable, Array.Empty<Mod>());
                    var healthProcessor = instance.CreateHealthProcessor(0);

                    healthProcessor.CanFail = () => false;
                    healthProcessor.TriggerFailure();
                    if (healthProcessor.HasFailed)
                        throw new InvalidOperationException(@"HealthProcessor entered failed state despite CanFail = false (NoFail guard broken).");

                    drawableRuleset.SetRecordTarget(new Score { ScoreInfo = scoreInfo });
                    drawableRuleset.SetRecordTarget(null!);
                });
            }

            return issues;
        }

        private static void runStage(List<string> issues, string stageName, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                issues.Add($@"{stageName} failed: {formatException(ex)}");
            }
        }

        private static Beatmap decodeSampleBeatmap()
        {
            const string sample_osu = """
                osu file format v14

                [General]
                AudioFilename: virtual
                AudioLeadIn: 0
                PreviewTime: -1
                Countdown: 0
                SampleSet: Normal
                StackLeniency: 0.7
                Mode: 0

                [Metadata]
                Title:Somtum PreProd Ruleset Audit
                Artist:Somtum
                Creator:Somtum
                Version:Audit

                [Difficulty]
                HPDrainRate:5
                CircleSize:4
                OverallDifficulty:8
                ApproachRate:9
                SliderMultiplier:1.4
                SliderTickRate:1

                [TimingPoints]
                0,333.333333333333,4,2,0,100,1,0
                1000,-100,4,2,0,100,0,0

                [HitObjects]
                64,192,500,1,0,0:0:0:0:
                192,128,833,1,0,0:0:0:0:
                320,256,1166,1,0,0:0:0:0:
                448,192,1500,5,0,0:0:0:0:
                128,128,1833,2,0,L|268:128,1,140
                384,256,2500,2,0,B|384:180|244:180,2,140
                256,192,3500,1,0,0:0:0:0:
                128,256,3666,1,0,0:0:0:0:
                384,128,3833,1,0,0:0:0:0:
                256,192,4200,12,0,5000,0:0:0:0:
                """;

            using var mem = new MemoryStream(Encoding.UTF8.GetBytes(sample_osu));
            using var reader = new LineBufferedReader(mem);
            return osu.Game.Beatmaps.Formats.Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
        }

        private static async Task<List<APISomtumCustomRuleset>> fetchEnabledRulesetsAsync(string cacheRoot)
        {
            string? explicitJsonPath = Environment.GetEnvironmentVariable(@"SOMTUM_CUSTOM_RULESETS_JSON");

            if (!string.IsNullOrWhiteSpace(explicitJsonPath))
            {
                var parsed = JsonConvert.DeserializeObject<APISomtumCustomRulesets>(await File.ReadAllTextAsync(explicitJsonPath));
                return parsed?.Rulesets ?? new List<APISomtumCustomRuleset>();
            }

            string baseUrl = (Environment.GetEnvironmentVariable(@"SOMTUM_CUSTOM_RULESETS_URL") ?? @"https://osu.somtum.fun").TrimEnd('/');
            string manifestCachePath = Path.Combine(cacheRoot, @"enabled-rulesets-manifest.json");

            try
            {
                var live = await fetchLiveRulesetsFromServerAsync(baseUrl);

                if (live.Count > 0)
                {
                    await File.WriteAllTextAsync(manifestCachePath, JsonConvert.SerializeObject(new APISomtumCustomRulesets { Rulesets = live }, Formatting.Indented));
                    return live;
                }
            }
            catch (HttpRequestException ex)
            {
                if (File.Exists(manifestCachePath))
                {
                    TestContext.Out.WriteLine($@"Network unavailable ({ex.Message}); falling back to cached manifest {manifestCachePath}.");
                    var cached = JsonConvert.DeserializeObject<APISomtumCustomRulesets>(await File.ReadAllTextAsync(manifestCachePath));
                    if (cached?.Rulesets.Count > 0)
                        return cached.Rulesets;
                }

                Assert.Ignore($@"Skipping online custom rulesets audit (cannot reach {baseUrl} and no cached manifest exists): {ex.Message}");
            }

            return new List<APISomtumCustomRuleset>();
        }

        private static async Task<List<APISomtumCustomRuleset>> fetchLiveRulesetsFromServerAsync(string baseUrl)
        {
            string? apiToken = Environment.GetEnvironmentVariable(@"SOMTUM_API_TOKEN");

            if (!string.IsNullOrWhiteSpace(apiToken))
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $@"{baseUrl}/api/v2/tomyum/rulesets");
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(@"Bearer", apiToken);
                using var resp = await http.SendAsync(req);
                resp.EnsureSuccessStatusCode();
                var parsed = JsonConvert.DeserializeObject<APISomtumCustomRulesets>(await resp.Content.ReadAsStringAsync());
                if (parsed?.Rulesets.Count > 0)
                    return parsed.Rulesets;
            }

            // Try public JSON endpoint if present; otherwise extract full ruleset definitions from public profile initialData (/users/2/<slug>).
            using (var directResp = await http.GetAsync($@"{baseUrl}/tomyum/rulesets.json"))
            {
                if (directResp.IsSuccessStatusCode)
                {
                    var parsed = JsonConvert.DeserializeObject<APISomtumCustomRulesets>(await directResp.Content.ReadAsStringAsync());
                    if (parsed?.Rulesets.Count > 0)
                        return parsed.Rulesets;
                }
            }

            string profileHtml = await http.GetStringAsync($@"{baseUrl}/users/2");
            JObject rootData = extractInitialDataJson(profileHtml, $@"{baseUrl}/users/2");

            var slugs = rootData[@"tomyum_custom_rulesets"]?
                        .Select(t => t[@"slug"]?.ToString())
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .Cast<string>()
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList() ?? new List<string>();

            var results = new List<APISomtumCustomRuleset>(slugs.Count);

            foreach (string slug in slugs)
            {
                string slugUrl = $@"{baseUrl}/users/2/{Uri.EscapeDataString(slug)}";
                string slugHtml = await http.GetStringAsync(slugUrl);
                JObject slugData = extractInitialDataJson(slugHtml, slugUrl);
                var entryToken = slugData[@"tomyum_custom_ruleset"];

                if (entryToken != null && entryToken.Type == JTokenType.Object)
                {
                    var entry = entryToken.ToObject<APISomtumCustomRuleset>();
                    if (entry != null && entry.ID > 0 && !string.IsNullOrWhiteSpace(entry.Assembly))
                        results.Add(entry);
                }
            }

            return results;
        }

        private static JObject extractInitialDataJson(string html, string url)
        {
            var match = initial_data_regex.Match(html);
            if (!match.Success)
                throw new InvalidOperationException($@"Could not locate initial JSON data on {url}.");

            string raw = match.Groups[1].Success ? match.Groups[1].Value : WebUtility.HtmlDecode(match.Groups[2].Value);
            return JObject.Parse(raw);
        }

        private static async Task<string> ensureCachedRulesetDllAsync(string cacheRoot, APISomtumCustomRuleset entry)
        {
            string expectedHash = entry.Sha256.Trim().ToLowerInvariant();
            string fileName = entry.Assembly.EndsWith(@".dll", StringComparison.OrdinalIgnoreCase)
                ? entry.Assembly
                : entry.Assembly + @".dll";
            string dir = Path.Combine(cacheRoot, expectedHash);
            string targetPath = Path.Combine(dir, fileName);

            if (File.Exists(targetPath) && string.Equals(computeSha256(targetPath), expectedHash, StringComparison.OrdinalIgnoreCase))
                return targetPath;

            Directory.CreateDirectory(dir);
            string tempFile = targetPath + @".tmp-" + Guid.NewGuid().ToString(@"N");

            using (var resp = await http.GetAsync(entry.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(tempFile);
                await resp.Content.CopyToAsync(fs);
            }

            string actualHash = computeSha256(tempFile);

            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(tempFile);
                throw new InvalidOperationException($@"SHA-256 mismatch for {entry.DownloadUrl}: expected {expectedHash}, got {actualHash}.");
            }

            if (entry.Size > 0)
            {
                long actualSize = new System.IO.FileInfo(tempFile).Length;
                if (actualSize != entry.Size)
                {
                    File.Delete(tempFile);
                    throw new InvalidOperationException($@"Size mismatch for {entry.DownloadUrl}: expected {entry.Size} B, got {actualSize} B.");
                }
            }

            File.Move(tempFile, targetPath, overwrite: true);
            return targetPath;
        }

        private static string computeSha256(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }

        private static string formatException(Exception ex)
        {
            var sb = new StringBuilder();
            Exception? cur = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;

            while (cur != null)
            {
                if (sb.Length > 0)
                    sb.Append(@" --> ");

                sb.Append($@"{cur.GetType().Name}: {cur.Message}");
                cur = cur.InnerException;
            }

            return sb.ToString();
        }

        private static string RuntimeInformationSummary() => $@"{System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}";
    }
}
