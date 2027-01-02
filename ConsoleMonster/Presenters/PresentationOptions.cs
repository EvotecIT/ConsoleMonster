using System;
using System.Globalization;
using ConsoleMonster.Canvas;
using PowerForge.Fluent;

namespace ConsoleMonster.Presenters {
    /// <summary>
    /// Culture, reference time and time zone for presenting values. Tables, record views, cards and key/value lists take
    /// one, so output is deterministic when these are fixed (tests, snapshots) and follows the user's settings otherwise.
    /// </summary>
    [Fluent]
    public sealed class PresentationOptions {
        /// <summary>The culture for numbers and dates, or null for the render culture (the profile's <see cref="Capabilities.TerminalProfile.Culture"/>, else the current culture).</summary>
        public CultureInfo? Culture { get; set; }

        /// <summary>The reference time for relative dates, or null for CONSOLEMONSTER_NOW (recordings/tests) and then the current time at render.</summary>
        public DateTimeOffset? Now { get; set; }

        /// <summary>The time zone to convert dates to, or null to show each date in its own time.</summary>
        public TimeZoneInfo? TimeZone { get; set; }

        /// <summary>Creates a presenter context for a render.</summary>
        /// <param name="render">The render context.</param>
        /// <returns>The presenter context.</returns>
        public PresenterContext CreateContext(RenderContext render) => new PresenterContext(render, Culture, Now, TimeZone);

        /// <summary>Reads the presentation clock: CONSOLEMONSTER_NOW when it is a valid ISO timestamp, otherwise the current local time.
        /// This affects displayed timestamps, not elapsed-time measurements or scheduling.</summary>
        /// <returns>The reference time, retaining the configured timestamp's offset.</returns>
        public static DateTimeOffset ReferenceNow() {
            string? text = Environment.GetEnvironmentVariable("CONSOLEMONSTER_NOW");
            if (!string.IsNullOrWhiteSpace(text) && DateTimeOffset.TryParseExact(text,
                new[] { "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", "yyyy-MM-dd'T'HH:mm:ss'Z'" },
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset now)) {
                return now;
            }
            return DateTimeOffset.Now;
        }
    }
}
