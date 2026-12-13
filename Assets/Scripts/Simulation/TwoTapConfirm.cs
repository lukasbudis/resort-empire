using System;

namespace ResortEmpire
{
    /// <summary>
    /// Potvrdenie druhým ťuknutím (SCRUM-193): prvé ťuknutie akciu len pripraví, druhé do
    /// stanoveného času ju potvrdí. Po uplynutí času sa začína odznova. Čas dodáva volajúci,
    /// takže trieda nezávisí od Unity a dá sa testovať v Edit Mode.
    /// </summary>
    public sealed class TwoTapConfirm
    {
        public const float DefaultWindowSeconds = 3f;

        private readonly float windowSeconds;
        private bool armed;
        private float armedUntil;

        public TwoTapConfirm(float windowSeconds = DefaultWindowSeconds)
        {
            if (float.IsNaN(windowSeconds) || float.IsInfinity(windowSeconds) || windowSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(windowSeconds));

            this.windowSeconds = windowSeconds;
        }

        /// <summary>Čaká sa práve na potvrdzujúce ťuknutie?</summary>
        public bool IsArmed(float now) => armed && now <= armedUntil;

        /// <summary>Ťuknutie v čase <paramref name="now"/>. Vráti true, ak potvrdilo predchádzajúce.</summary>
        public bool Tap(float now)
        {
            if (IsArmed(now))
            {
                armed = false;
                return true;
            }

            armed = true;
            armedUntil = now + windowSeconds;
            return false;
        }

        public void Cancel() => armed = false;
    }
}
