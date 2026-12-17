// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using osu.Framework.Bindables;
using osu.Framework.Utils;
using osu.Game.Rulesets.Judgements;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.Scoring
{
    public abstract partial class HealthProcessor : JudgementProcessor
    {
        /// <summary>
        /// Invoked when the <see cref="ScoreProcessor"/> is in a failed state.
        /// Return true if the fail was permitted.
        /// </summary>
        public event Func<bool>? Failed;

        private Func<HealthProcessor, JudgementResult, bool>? failConditions;
        private Func<HealthProcessor, JudgementResult, bool>[]? failConditionsCache;

        /// <summary>
        /// Additional conditions on top of <see cref="CheckDefaultFailCondition"/> that cause a failing state.
        /// </summary>
        public event Func<HealthProcessor, JudgementResult, bool>? FailConditions
        {
            add
            {
                failConditions += value;
                failConditionsCache = null;
            }
            remove
            {
                failConditions -= value;
                failConditionsCache = null;
            }
        }

        /// <summary>
        /// The current health.
        /// </summary>
        public readonly BindableDouble Health = new BindableDouble(1) { MinValue = 0, MaxValue = 1 };

        /// <summary>
        /// Whether this ScoreProcessor has already triggered the failed state.
        /// </summary>
        public bool HasFailed { get; private set; }

        /// <summary>
        /// Optional guard checked before <see cref="Failed"/> subscribers run (e.g. when NoFail, replay playback,
        /// spectating, or editor test play blocks failure), preventing custom rulesets that subscribe to
        /// <see cref="Failed"/> before <see cref="Screens.Play.Player"/> (such as Touhosu) from killing or hiding
        /// the player entity when failing is suppressed.
        /// </summary>
        internal Func<bool>? CanFail { get; set; }

        /// <summary>
        /// List of <see cref="HealthValue"/>s which constitute a health graph.
        /// </summary>
        private List<HealthValue> healthGraph { get; } = new List<HealthValue>();

        /// <summary>
        /// Immediately triggers a failure for this HealthProcessor.
        /// </summary>
        public void TriggerFailure()
        {
            if (HasFailed)
                return;

            if (CanFail?.Invoke() == false)
                return;

            if (Failed != null)
            {
                foreach (Func<bool> handler in Failed.GetInvocationList())
                {
                    if (!handler())
                        return;
                }
            }

            HasFailed = true;
        }

        protected override void ApplyResultInternal(JudgementResult result)
        {
            result.HealthAtJudgement = Health.Value;
            result.FailedAtJudgement = HasFailed;

            if (HasFailed)
                return;

            Health.Value += GetHealthIncreaseFor(result);
            healthGraph.Add(new HealthValue(result.TimeAbsolute, Health.Value));

            if (meetsAnyFailCondition(result))
                TriggerFailure();
        }

        protected override void RevertResultInternal(JudgementResult result)
        {
            HasFailed = result.FailedAtJudgement;

            if (HasFailed)
                return;

            Health.Value = result.HealthAtJudgement;
            Debug.Assert(healthGraph.Count > 0);
            healthGraph.RemoveAt(healthGraph.Count - 1);
        }

        /// <summary>
        /// Retrieves the health increase for a <see cref="JudgementResult"/>.
        /// </summary>
        /// <param name="result">The <see cref="JudgementResult"/>.</param>
        /// <returns>The health increase.</returns>
        protected virtual double GetHealthIncreaseFor(JudgementResult result) => result.HealthIncrease;

        /// <summary>
        /// Checks whether the default conditions for failing are met.
        /// </summary>
        /// <returns><see langword="true"/> if failure should be invoked.</returns>
        protected virtual bool CheckDefaultFailCondition(JudgementResult result) => Precision.AlmostBigger(Health.MinValue, Health.Value);

        /// <summary>
        /// Whether the current state of <see cref="HealthProcessor"/> or the provided <paramref name="result"/> meets any fail condition.
        /// </summary>
        /// <param name="result">The judgement result.</param>
        private bool meetsAnyFailCondition(JudgementResult result)
        {
            if (CheckDefaultFailCondition(result))
                return true;

            if (failConditions != null)
            {
                var handlers = failConditionsCache;
                if (handlers == null)
                {
                    Delegate[] list = failConditions.GetInvocationList();
                    handlers = new Func<HealthProcessor, JudgementResult, bool>[list.Length];
                    for (int i = 0; i < list.Length; i++)
                        handlers[i] = (Func<HealthProcessor, JudgementResult, bool>)list[i];
                    failConditionsCache = handlers;
                }

                for (int i = 0; i < handlers.Length; i++)
                {
                    if (handlers[i](this, result))
                        return true;
                }
            }

            return false;
        }

        public void PopulateScore(ScoreInfo score)
        {
            score.HealthGraph = healthGraph;
        }

        protected override void Reset(bool storeResults)
        {
            base.Reset(storeResults);

            Health.Value = 1;
            HasFailed = false;
            healthGraph.Clear();
        }
    }
}
