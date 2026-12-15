using AITranscript.Domain;

namespace AITranscript.Tests;

internal static class SessionTestData
{
    public static RecordingSession CreateSession(DateTimeOffset? started = null, bool incomplete = false)
    {
        var start = started ?? DateTimeOffset.Parse("2026-12-15T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        DateTimeOffset? stop = incomplete ? null : start.AddMinutes(1);
        return new RecordingSession(Guid.NewGuid(), start, stop, "mic", "render", false,
            [new RecordingSegment(1, start, stop, "0001-microphone.wav", "0001-system.wav")]);
    }
}
