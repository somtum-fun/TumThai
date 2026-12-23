// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using osu.Framework;
using osu.Framework.Extensions;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Extensions;
using osu.Game.IO.Legacy;
using osu.Game.IO.Serialization;
using osu.Game.Online.Spectator;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Replays.Types;
using SharpCompress.Compressors.LZMA;

namespace osu.Game.Scoring.Legacy
{
    /// <summary>
    /// Encodes replays.
    /// </summary>
    /// <remarks>
    /// <b>When making <i>ANY</i> changes to the replay format to add new data, consider if:</b>
    /// <list type="bullet">
    /// <item><see cref="LATEST_VERSION"/> should be bumped accordingly,</item>
    /// <item>
    /// changes need to be made to <see cref="SpectatorClient"/> so that spectator server receives the new data being stored,
    /// as <b><i>spectator server</i> is responsible for the content of server-stored replays, <i>NOT</i> the client</b>.
    /// </item>
    /// </list>
    /// </remarks>
    public class LegacyScoreEncoder
    {
        /// <summary>
        /// Database version in stable-compatible YYYYMMDD format.
        /// Should be incremented if any changes are made to the format/usage.
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item><description>30000001: Appends <see cref="LegacyReplaySoloScoreInfo"/> to the end of scores.</description></item>
        /// <item><description>30000002: Score stored to replay calculated using the Score V2 algorithm. Legacy scores on this version are candidate to Score V1 -> V2 conversion.</description></item>
        /// <item><description>30000003: First version after converting legacy total score to standardised.</description></item>
        /// <item><description>30000004: Fixed mod multipliers during legacy score conversion. Reconvert all scores.</description></item>
        /// <item><description>30000005: Introduce combo exponent in the osu! gamemode. Reconvert all scores.</description></item>
        /// <item><description>30000006: Fix edge cases in conversion after combo exponent introduction that lead to NaNs. Reconvert all scores.</description></item>
        /// <item><description>30000007: Adjust osu!mania combo and accuracy portions and judgement scoring values. Reconvert all scores.</description></item>
        /// <item><description>30000008: Add accuracy conversion. Reconvert all scores.</description></item>
        /// <item><description>30000009: Fix edge cases in conversion for scores which have 0.0x mod multiplier on stable. Reconvert all scores.</description></item>
        /// <item><description>30000010: Fix mania score V1 conversion using score V1 accuracy rather than V2 accuracy. Reconvert all scores.</description></item>
        /// <item><description>30000011: Re-do catch scoring to mirror stable Score V2 as closely as feasible. Reconvert all scores.</description></item>
        /// <item><description>
        /// 30000012: Fix incorrect total score conversion on selected beatmaps after implementing the more correct
        /// <see cref="LegacyRulesetExtensions.CalculateDifficultyPeppyStars"/> method. Reconvert all scores.
        /// </description></item>
        /// <item><description>30000013: All local scores will use lazer definitions of ranks for consistency. Recalculates the rank of all scores.</description></item>
        /// <item><description>30000014: Fix edge cases in conversion for osu! scores on selected beatmaps. Reconvert all scores.</description></item>
        /// <item><description>30000015: Fix osu! standardised score estimation algorithm violating basic invariants. Reconvert all scores.</description></item>
        /// <item><description>30000016: Fix taiko standardised score estimation algorithm not including swell tick score gain into bonus portion. Reconvert all scores.</description></item>
        /// <item><description>30000017: Mod score multiplier rebalance. Recalculates the <see cref="ScoreInfo.TotalScore"/> of all scores with <see cref="ScoreInfo.TotalScoreWithoutMods"/> present.</description></item>
        /// <item><description>30000018: Further improvements to taiko standardised score estimation algorithm. Reconvert all scores.</description></item>
        /// <item><description>30000019: Fix back-to-front combo and accuracy proportions in mania standardised score estimation algorithm. Reconvert all scores.</description></item>
        /// </list>
        /// </remarks>
        public const int LATEST_VERSION = 30000019;

        /// <summary>
        /// The first stable-compatible YYYYMMDD format version given to lazer usage of replays.
        /// </summary>
        public const int FIRST_LAZER_VERSION = 30000000;

        private readonly Score score;
        private readonly IBeatmap? beatmap;

        /// <summary>
        /// Create a new score encoder for a specific score.
        /// </summary>
        /// <param name="score">The score to be encoded.</param>
        /// <param name="beatmap">The beatmap used to convert frames for the score. May be null if the frames are already <see cref="LegacyReplayFrame"/>s.</param>
        /// <exception cref="ArgumentException"></exception>
        public LegacyScoreEncoder(Score score, IBeatmap? beatmap)
        {
            this.score = score;
            this.beatmap = beatmap;

            if (beatmap == null && !score.Replay.Frames.All(f => f is LegacyReplayFrame))
                throw new ArgumentException(@"Beatmap must be provided if frames are not already legacy frames.", nameof(beatmap));

            if (!score.ScoreInfo.Ruleset.IsLegacyRuleset() && !CanEncodeCustom(score))
                throw new ArgumentException(@"Only scores in the osu, taiko, catch, or mania rulesets can be encoded to the legacy score format.", nameof(score));
        }

        /// <summary>
        /// TumThai: the ruleset byte of a custom ruleset's replay, followed by the ruleset's short name. Only TumThai reads
        /// these (they stay on the player's computer: the replay of a custom-ruleset play isn't uploaded).
        /// </summary>
        public const byte CUSTOM_RULESET_ID = 255;

        /// <summary>TumThai: whether a custom ruleset's score can be saved with its replay (every frame converts to legacy or custom action stream).</summary>
        public static bool CanEncodeCustom(Score score) =>
            !score.ScoreInfo.Ruleset.IsLegacyRuleset()
            && !string.IsNullOrEmpty(score.ScoreInfo.Ruleset.ShortName)
            && (score.Replay.Frames.All(f => f is LegacyReplayFrame or IConvertibleReplayFrame)
                || CustomActionReplaySupport.CanEncodeFrames(score.Replay.Frames));

        public void Encode(Stream stream, bool leaveOpen = false)
        {
            using (SerializationWriter sw = new SerializationWriter(stream, leaveOpen))
            {
                if (score.ScoreInfo.Ruleset.IsLegacyRuleset())
                    sw.Write((byte)(score.ScoreInfo.Ruleset.OnlineID));
                else
                {
                    sw.Write(CUSTOM_RULESET_ID);
                    sw.Write(score.ScoreInfo.Ruleset.ShortName);
                }

                sw.Write(score.ScoreInfo.TotalScoreVersion);
                sw.Write(score.ScoreInfo.BeatmapInfo!.MD5Hash);
                sw.Write(score.ScoreInfo.User.Username);
                sw.Write(FormattableString.Invariant($"lazer-{score.ScoreInfo.User.Username}-{score.ScoreInfo.Date}").ComputeMD5Hash());
                sw.Write((ushort)(score.ScoreInfo.GetCount300() ?? 0));
                sw.Write((ushort)(score.ScoreInfo.GetCount100() ?? 0));
                sw.Write((ushort)(score.ScoreInfo.GetCount50() ?? 0));
                sw.Write((ushort)(score.ScoreInfo.GetCountGeki() ?? 0));
                sw.Write((ushort)(score.ScoreInfo.GetCountKatu() ?? 0));
                sw.Write((ushort)(score.ScoreInfo.GetCountMiss() ?? 0));
                sw.Write((int)(score.ScoreInfo.TotalScore));
                sw.Write((ushort)score.ScoreInfo.MaxCombo);
                sw.Write(score.ScoreInfo.IsPerfect());
                sw.Write((int)score.ScoreInfo.Ruleset.CreateInstance().ConvertToLegacyMods(score.ScoreInfo.Mods));

                sw.Write(getHpGraphFormatted());
                sw.Write(score.ScoreInfo.Date.DateTime);
                sw.WriteByteArray(createReplayData());
                sw.Write(score.ScoreInfo.LegacyOnlineID);
                writeModSpecificData(score.ScoreInfo, sw);
                sw.WriteByteArray(createScoreInfoData());
            }
        }

        private void writeModSpecificData(ScoreInfo score, SerializationWriter sw)
        {
        }

        private byte[] createReplayData() => compress(buildReplayContent());

        private byte[] createScoreInfoData()
        {
            var soloScoreInfo = LegacyReplaySoloScoreInfo.FromScore(score.ScoreInfo);

            if (!score.ScoreInfo.Ruleset.IsLegacyRuleset())
            {
                double offset = beatmap?.BeatmapVersion < 5 ? -LegacyBeatmapDecoder.EARLY_VERSION_TIMING_OFFSET : 0;

                if (score.Replay?.CustomTouchFrames is { Count: > 0 } touchFrames)
                    soloScoreInfo.CustomTouchReplay = LegacyReplaySoloScoreInfo.EncodeTouchFrames(touchFrames, offset);

                if (score.Replay?.Frames is { Count: > 0 } frames && CustomActionReplaySupport.CanEncodeFrames(frames))
                    soloScoreInfo.CustomActionReplay = CustomActionReplaySupport.EncodeFrames(frames, offset);
            }

            return compress(soloScoreInfo.Serialize());
        }

        private static LzmaEncoderProperties createLzmaProperties(long uncompressedBytes)
        {
            // Right-size the LZMA dictionary to the payload and cap mobile at 64 KiB so SharpCompress's
            // BinTree/InWindow buffers don't allocate ~28 MiB of LOH arrays per stream (~56 MiB per .osr).
            // The dictionary size is written into the 5-byte LZMA properties header, keeping full .osr compatibility.
            int maxDictionary = RuntimeInfo.IsMobile ? (1 << 16) : (1 << 21);
            int numFastBytes = RuntimeInfo.IsMobile ? 64 : 255;
            uint clampedLength = (uint)Math.Clamp(uncompressedBytes, 1 << 12, maxDictionary);
            int dictionarySize = (int)BitOperations.RoundUpToPowerOf2(clampedLength);

            return new LzmaEncoderProperties(false, dictionarySize, numFastBytes);
        }

        private byte[] compress(string data)
        {
            int byteCount = Encoding.ASCII.GetByteCount(data);
            byte[] rented = ArrayPool<byte>.Shared.Rent(Math.Max(byteCount, 1));

            try
            {
                int written = Encoding.ASCII.GetBytes(data, 0, data.Length, rented, 0);

                using (var outStream = new MemoryStream())
                {
                    using (var lzma = LzmaStream.Create(createLzmaProperties(written), false, outStream))
                    {
                        outStream.Write(lzma.Properties);

                        long fileSize = written;
                        for (int i = 0; i < 8; i++)
                            outStream.WriteByte((byte)(fileSize >> (8 * i)));

                        lzma.Write(rented, 0, written);
                    }

                    return outStream.ToArray();
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        private byte[] compress(StringBuilder data)
        {
            long fileSize = 0;
            int maxChunkChars = 0;

            foreach (ReadOnlyMemory<char> chunk in data.GetChunks())
            {
                fileSize += Encoding.ASCII.GetByteCount(chunk.Span);
                if (chunk.Length > maxChunkChars)
                    maxChunkChars = chunk.Length;
            }

            byte[] rented = ArrayPool<byte>.Shared.Rent(Math.Max(Encoding.ASCII.GetMaxByteCount(maxChunkChars), 1));

            try
            {
                using (var outStream = new MemoryStream())
                {
                    using (var lzma = LzmaStream.Create(createLzmaProperties(fileSize), false, outStream))
                    {
                        outStream.Write(lzma.Properties);

                        for (int i = 0; i < 8; i++)
                            outStream.WriteByte((byte)(fileSize >> (8 * i)));

                        foreach (ReadOnlyMemory<char> chunk in data.GetChunks())
                        {
                            if (chunk.IsEmpty)
                                continue;

                            int written = Encoding.ASCII.GetBytes(chunk.Span, rented);
                            lzma.Write(rented, 0, written);
                        }
                    }

                    return outStream.ToArray();
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        private StringBuilder buildReplayContent()
        {
            // Cap initial chunk capacity at 8,000 chars so long replays chain non-LOH chunks instead of allocating a monolithic LOH char[] + string + byte[].
            int initialCapacity = Math.Min((score.Replay?.Frames.Count ?? 0) * 24 + 16, 8000);
            StringBuilder replayData = new StringBuilder(initialCapacity);

            // As this is baked into hitobject timing (see `LegacyBeatmapDecoder`) we also need to apply this to replay frame timing.
            double offset = beatmap?.BeatmapVersion < 5 ? -LegacyBeatmapDecoder.EARLY_VERSION_TIMING_OFFSET : 0;

            int lastTime = 0;

            if (score.Replay != null && !CustomActionReplaySupport.CanEncodeFrames(score.Replay.Frames))
            {
                foreach (var f in score.Replay.Frames)
                {
                    var legacyFrame = getLegacyFrame(f);

                    // Rounding because stable could only parse integral values
                    int time = (int)Math.Round(legacyFrame.Time + offset);
                    replayData.Append(FormattableString.Invariant($"{time - lastTime}|{legacyFrame.MouseX ?? 0}|{legacyFrame.MouseY ?? 0}|{(int)legacyFrame.ButtonState},"));
                    lastTime = time;
                }
            }

            // Warning: this is purposefully hardcoded as a string rather than interpolating, as in some cultures the minus sign is not encoded as the standard ASCII U+00C2 codepoint,
            // which then would break decoding.
            replayData.Append(@"-12345|0|0|0");
            return replayData;
        }

        private LegacyReplayFrame getLegacyFrame(ReplayFrame replayFrame)
        {
            switch (replayFrame)
            {
                case LegacyReplayFrame legacyFrame:
                    return legacyFrame;

                case IConvertibleReplayFrame convertibleFrame:
                    Debug.Assert(beatmap != null);
                    return convertibleFrame.ToLegacy(beatmap);

                default:
                    throw new ArgumentException(@"Frame could not be converted to legacy frames", nameof(replayFrame));
            }
        }

        // https://github.com/peppy/osu-stable-reference/blob/6b3838c41c4b8005cadf7db0b503ae967776d9f9/osu!/GameplayElements/Scoring/Score.cs#L374-L401
        private string getHpGraphFormatted()
        {
            if (score.ScoreInfo.HealthGraph.Count == 0)
                return string.Empty;

            var graphData = new StringBuilder();
            double lastTime = double.MinValue;

            for (int i = 0; i < score.ScoreInfo.HealthGraph.Count; ++i)
            {
                var point = score.ScoreInfo.HealthGraph[i];

                if (i == 0 || i == score.ScoreInfo.HealthGraph.Count - 1 || point.Time - lastTime > 2000)
                {
                    lastTime = point.Time;
                    graphData.AppendFormat(@"{0}|{1},",
                        Math.Round(point.Time, 2).ToString(CultureInfo.InvariantCulture),
                        Math.Round(point.Health, 2).ToString(CultureInfo.InvariantCulture));
                }
            }

            return graphData.ToString();
        }
    }
}
