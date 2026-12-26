// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace EncoDeck.Core.State;

/// <summary>Seconds in each posture category. Times when posture was unknown are excluded.</summary>
public readonly record struct SpineDuration(int Good, int Mild, int Heavy)
{
    public int WearSeconds => Good + Mild + Heavy;
    public int HeadDownSeconds => Mild + Heavy;
    public int? HeadDownPercent => WearSeconds > 0 ? HeadDownSeconds * 100 / WearSeconds : null;
}

public sealed record SpineHealthState
{
    public const int Days = 7;
    public bool Active { get; init; }
    public bool StorageFailed { get; init; }
    public bool? Calibrated { get; init; }
    public bool Calibrating { get; init; }
    public bool Reading { get; init; }
    public bool SyncFailed { get; init; }
    public DateTimeOffset? LastRead { get; init; }
    public ImmutableDictionary<DateTimeOffset, SpineDuration> Hours { get; init; } =
        ImmutableDictionary<DateTimeOffset, SpineDuration>.Empty;

    // The device may temporarily drop control or renegotiate capabilities without changing
    // the selected device. Drop live flags then, preserving the selected device's history.
    public static DeviceState EndSession(DeviceState state) => state with
    {
        SpineHealth = new()
        {
            LastRead = state.SpineHealth.LastRead,
            Hours = state.SpineHealth.Hours,
            StorageFailed = state.SpineHealth.StorageFailed,
        },
        Toggles = state.Toggles.Remove(DeviceToggle.SpineMonitoring).Remove(DeviceToggle.SpineFatigueReminder)
            .Remove(DeviceToggle.SpineExerciseReminder).Remove(DeviceToggle.SpineReminderTone),
    };

    public static DateTimeOffset StartOfWeek(TimeProvider time)
    {
        var first = time.GetLocalNow().Date.AddDays(1 - Days);
        return new(first, time.LocalTimeZone.GetUtcOffset(first));
    }

    public SpineDuration ForDay(DateTime date, TimeZoneInfo zone)
    {
        int good = 0, mild = 0, heavy = 0;
        foreach (var (start, duration) in Hours)
        {
            if (TimeZoneInfo.ConvertTime(start, zone).Date != date.Date) continue;
            good += duration.Good;
            mild += duration.Mild;
            heavy += duration.Heavy;
        }
        return new(good, mild, heavy);
    }
}
