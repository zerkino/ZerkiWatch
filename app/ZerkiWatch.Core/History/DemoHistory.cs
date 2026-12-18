using ZerkiWatch.Core.Localization;

namespace ZerkiWatch.Core.History;

/// <summary>
/// An invented history, the same every time: a week of minutes, 200 days of totals and 35 days of programs, so that the history screen
/// can be looked at (and photographed by the tests) without waiting for a real week of measures. Only the folder it is given is written.
/// The last hour looks like the live demo numbers, so that the curves go on smoothly into what is measured next.
/// </summary>
public static class DemoHistory
{
    /// <summary>Days of totals before the week of minutes.</summary>
    public const int OlderDays = 200;

    private const double BytesPerMbpsMinute = 125_000.0 * 60.0;

    // the speed of a quiet day (Mbps) by hour: night, morning, a lunch peak, the evening with the series, the night again
    private static readonly (double Hour, double Mbps)[] Shape =
    {
        (0, 0.05), (6, 0.05), (7.5, 0.5), (9, 1.0), (12, 1.2), (13, 1.8), (15, 1.0), (18, 1.4), (19.5, 5), (22, 5.5), (23.5, 1.5), (24, 0.05),
    };

    // who uses the network: name, share of the day, share of it that is sent, true for a Windows service
    private static readonly (string Name, double Share, double Sent, bool Service)[] Programs =
    {
        ("Steam", 0.36, 0.02, false),
        ("Google Chrome", 0.20, 0.07, false),
        ("OneDrive", 0.055, 0.40, false),
        ("Spotify", 0.05, 0.02, false),
        ("qBittorrent", 0.045, 0.60, false),
        ("Discord", 0.04, 0.30, false),
        ("Microsoft Edge", 0.035, 0.08, false),
        ("Microsoft Teams", 0.03, 0.42, false),
        ("Mozilla Firefox", 0.025, 0.08, false),
        ("Dropbox", 0.018, 0.35, false),
        ("Slack", 0.008, 0.25, false),
        ("Visual Studio Code", 0.004, 0.10, false),
        ("Notepad++", 0.0002, 0.10, false),
        ("@others", 0.01, 0.30, false),
        ("@system", 0.04, 0.10, true),
        ("Windows Update", 0.055, 0.01, true),
        ("Background Intelligent Transfer Service", 0.02, 0.03, true),
        ("DNS Client", 0.003, 0.50, true),
        ("Microsoft Defender Antivirus Service", 0.012, 0.15, true),
    };

    /// <summary>Replaces the history of the store and the programs of <paramref name="apps"/> by the invented ones (both are written to their files).</summary>
    public static void Fill(HistoryStore store, AppTotals apps, DateTime nowLocal)
    {
        DateTime end = new(nowLocal.Year, nowLocal.Month, nowLocal.Day, nowLocal.Hour, nowLocal.Minute, 0);   // the minute that goes on is not written yet
        DateTime start = end.AddDays(-HistoryStore.KeepDays);

        var records = new List<MinuteRecord>(HistoryStore.KeepDays * 1440);
        for (DateTime t = start; t < end; t = t.AddMinutes(1))
        {
            MinuteRecord? r = Minute(t, end);
            if (r != null) records.Add(r.Value);
        }

        var older = new List<DayTotal>(OlderDays);
        for (int back = OlderDays; back >= 1; back--) older.Add(OlderDay(start.Date.AddDays(-back), end));
        store.Import(records, older);

        FillPrograms(store, apps, end);
    }

    private static void FillPrograms(HistoryStore store, AppTotals apps, DateTime end)
    {
        var rows = new List<(DateTime Day, bool Service, string Name, double Rx, double Tx)>();
        DateTime today = end.Date;
        for (int back = AppTotals.KeepDays - 1; back >= 0; back--)
        {
            DateTime day = today.AddDays(-back);
            Bytes total = store.DayBytes(day);
            double all = total.Rx + total.Tx;
            if (all <= 0) continue;
            long dayId = DayId(day);
            for (int i = 0; i < Programs.Length; i++)
            {
                (string name, double share, double sent, bool service) = Programs[i];
                double luck = Hash(dayId, 200 + i);
                double part = all * share * 0.95 * (0.25 + 1.5 * luck * luck + 0.25 * luck);   // Steam has big days and small days
                if (part < 1) continue;
                string shown = name == "@others" ? Lang.T("app.others") : name == "@system" ? Lang.T("app.system") : name;
                rows.Add((day, service, shown, Math.Round(part * (1 - sent)), Math.Round(part * sent)));
            }
        }
        apps.Import(rows);
        apps.Save(end);
    }

    private static long DayId(DateTime day) => (long)Math.Floor((day.Date - MinuteRecord.Epoch).TotalDays);

    /// <summary>One whole day of the past, taken from the same model as the minutes (one minute in ten is enough for a total).</summary>
    private static DayTotal OlderDay(DateTime day, DateTime end)
    {
        double rx = 0;
        double tx = 0;
        for (int m = 0; m < 1440; m += 10)
        {
            MinuteRecord? r = Minute(day.AddMinutes(m), end);
            if (r == null) continue;
            rx += r.Value.RxBytes * 10;
            tx += r.Value.TxBytes * 10;
        }
        return new DayTotal(day, Math.Round(rx), Math.Round(tx));
    }

    /// <summary>What the computer did during one minute, or null when it was off.</summary>
    private static MinuteRecord? Minute(DateTime t, DateTime end)
    {
        long dayId = DayId(t);
        double minuteOfDay = t.TimeOfDay.TotalMinutes;
        double age = (end - t).TotalMinutes;
        double live = age <= 50 ? 1 : age >= 110 ? 0 : (110 - age) / 60;   // the last 50 minutes look like the live demo, and fade into the day before
        if (live == 0 && !IsOn(minuteOfDay, dayId)) return null;

        double index = MinuteRecord.IndexOf(t);
        bool weekend = t.DayOfWeek == DayOfWeek.Saturday || t.DayOfWeek == DayOfWeek.Sunday;

        // network
        double quiet = Profile(minuteOfDay / 60.0) * (0.45 + 1.1 * Wave(index, 6, 120)) + 0.3 * Wave(index, 2, 121);
        (double callDl, double callUl) = Call(t, dayId, weekend);
        double big = Download(minuteOfDay, dayId, weekend);
        double dl = quiet + callDl + big;
        double hour = minuteOfDay / 60.0;
        double ul = 0.05 + 0.05 * quiet + (hour > 8 && hour < 23 ? 0.25 : 0.06) * Wave(index, 8, 130) + callUl + Backup(minuteOfDay, dayId) + 0.03 * big;

        // processor, memory and graphics card
        double play = Gaming(minuteOfDay, dayId, weekend);
        double cpu = 5 + 9 * Wave(index, 9, 100) + 0.3 * Math.Min(dl, 60) + 38 * play * (0.7 + 0.3 * Wave(index, 4, 101));
        double ram = 40 + 20 * (1 - Math.Exp(-HoursOn(minuteOfDay, dayId) / 3.0)) + 4 * Wave(index, 90, 102) + 9 * play;
        double gpu = 1.5 + 4 * Wave(index, 15, 110) + 86 * play * (0.6 + 0.4 * Wave(index, 3, 111));

        if (live > 0)
        {
            double liveDl = 94 + 38 * Math.Sin(index / 5.9) + 12 * Math.Sin(index / 1.8) + 6 * Hash((long)index, 140);
            double liveUl = 6.8 + 3.2 * Math.Sin(index / 4.6 + 1) + Hash((long)index, 141);
            double liveCpu = 34 + 22 * Math.Sin(index / 6.3) + 5 * Hash((long)index, 142);
            double liveRam = 61 + 4 * Math.Sin(index / 22.0);
            double liveGpu = 41 + 24 * Math.Sin(index / 8.2 + 2) + 6 * Hash((long)index, 143);
            dl += (liveDl - dl) * live;
            ul += (liveUl - ul) * live;
            cpu += (liveCpu - cpu) * live;
            ram += (liveRam - ram) * live;
            gpu += (liveGpu - gpu) * live;
        }

        dl = Math.Round(Math.Max(0.01, dl), 3);
        ul = Math.Round(Math.Max(0.01, ul), 3);
        return new MinuteRecord(
            t,
            dl,
            ul,
            Math.Round(Math.Min(100, Math.Max(1, cpu)), 1),
            Math.Round(Math.Min(97, Math.Max(20, ram)), 1),
            Math.Round(Math.Min(100, Math.Max(0, gpu)), 1),
            Math.Round(dl * BytesPerMbpsMinute),
            Math.Round(ul * BytesPerMbpsMinute));
    }

    private static double Profile(double hour)
    {
        for (int i = 1; i < Shape.Length; i++)
        {
            if (hour > Shape[i].Hour) continue;
            double f = (hour - Shape[i - 1].Hour) / (Shape[i].Hour - Shape[i - 1].Hour);
            return Shape[i - 1].Mbps + (Shape[i].Mbps - Shape[i - 1].Mbps) * f;
        }
        return Shape[Shape.Length - 1].Mbps;
    }

    /// <summary>Some nights the computer is turned off: after midnight until the morning.</summary>
    private static bool IsOn(double minuteOfDay, long dayId)
    {
        if (Hash(dayId, 3) >= 0.55) return true;
        double from = 30 + 60 * Hash(dayId, 4);
        double to = 7 * 60 + 150 * Hash(dayId, 5);
        return minuteOfDay < from || minuteOfDay >= to;
    }

    private static double HoursOn(double minuteOfDay, long dayId)
    {
        if (Hash(dayId, 3) >= 0.55) return 24 + minuteOfDay / 60.0;   // it was not turned off at night
        double to = 7 * 60 + 150 * Hash(dayId, 5);
        return Math.Max(0, minuteOfDay - to) / 60.0;
    }

    /// <summary>A big download (a game, an update): on a third of the days (more on the weekend), in the evening, 8 to 38 minutes at 100 to 350 Mbps.</summary>
    private static double Download(double minuteOfDay, long dayId, bool weekend)
    {
        double sum = 0;
        for (int k = 0; k < 2; k++)
        {
            double chance = k == 0 ? (weekend ? 0.65 : 0.35) : 0.1;
            if (Hash(dayId, 20 + k) > chance) continue;
            double begin = (17 + 6 * Hash(dayId, 30 + k)) * 60;
            double length = 8 + 30 * Hash(dayId, 40 + k);
            double speed = 100 + 250 * Hash(dayId, 50 + k);
            double x = minuteOfDay - begin;
            if (x < 0 || x > length) continue;
            double edge = Math.Min(1, Math.Min(x, length - x) / 2.0);
            sum += speed * edge * (0.85 + 0.3 * Wave(minuteOfDay, 3, 60 + k));
        }
        return sum;
    }

    /// <summary>Two video calls on the days of work.</summary>
    private static (double Dl, double Ul) Call(DateTime t, long dayId, bool weekend)
    {
        if (weekend) return (0, 0);
        double minute = t.TimeOfDay.TotalMinutes;
        double dl = 0;
        double ul = 0;
        for (int k = 0; k < 2; k++)
        {
            double begin = k == 0 ? 10 * 60 + 15 * Hash(dayId, 70) : 14.5 * 60 + 20 * Hash(dayId, 72);
            double length = k == 0 ? 40 + 20 * Hash(dayId, 71) : 25 + 25 * Hash(dayId, 73);
            if (minute < begin || minute > begin + length) continue;
            dl += 3.5 + 1.5 * Wave(minute, 2, 74);
            ul += 2.8 + 1.2 * Wave(minute, 2, 75);
        }
        return (dl, ul);
    }

    /// <summary>A copy of the files to the cloud, at night, on some days.</summary>
    private static double Backup(double minuteOfDay, long dayId)
    {
        if (Hash(dayId, 80) > 0.3) return 0;
        double begin = 120 + 120 * Hash(dayId, 81);
        double length = 15 + 25 * Hash(dayId, 82);
        double x = minuteOfDay - begin;
        if (x < 0 || x > length) return 0;
        return (6 + 8 * Hash(dayId, 83)) * (0.8 + 0.4 * Wave(minuteOfDay, 3, 84));
    }

    /// <summary>A game, from 0 (none) to 1 (it works the graphics card hard): on most evenings, longer on the weekend.</summary>
    private static double Gaming(double minuteOfDay, long dayId, bool weekend)
    {
        if (Hash(dayId, 90) > (weekend ? 0.85 : 0.55)) return 0;
        double begin = (weekend ? 14 + 5 * Hash(dayId, 91) : 19 + 2 * Hash(dayId, 91)) * 60;
        double length = weekend ? 120 + 180 * Hash(dayId, 92) : 60 + 120 * Hash(dayId, 92);
        double x = minuteOfDay - begin;
        if (x < 0 || x > length) return 0;
        return Math.Min(1, Math.Min(x, length - x) / 5.0);
    }

    /// <summary>A number between 0 and 1 that changes smoothly, about once every <paramref name="scale"/> minutes.</summary>
    private static double Wave(double minutes, double scale, int salt)
    {
        double x = minutes / scale;
        long i = (long)Math.Floor(x);
        double f = x - i;
        f = f * f * (3 - 2 * f);
        return Hash(i, salt) * (1 - f) + Hash(i + 1, salt) * f;
    }

    /// <summary>A number between 0 and 1 that depends only on its two arguments (the same on every PC, every run).</summary>
    private static double Hash(long a, int salt)
    {
        unchecked
        {
            ulong x = (ulong)a * 0x9E3779B97F4A7C15UL + (ulong)(long)salt * 0xBF58476D1CE4E5B9UL + 0x94D049BB133111EBUL;
            x ^= x >> 30;
            x *= 0xBF58476D1CE4E5B9UL;
            x ^= x >> 27;
            x *= 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return (x >> 11) * (1.0 / 9007199254740992.0);
        }
    }
}
