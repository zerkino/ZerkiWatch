using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml.Controls;
using ZerkiWatch.Controls;
using ZerkiWatch.Core.Formatting;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch;

/// <summary>The Performance tab: processor, memory and network in detail (graphics card and disks come next).</summary>
public sealed partial class PerformancePage : UserControl
{
    private const int Keep = 60;
    private readonly RingGauge _cpuRing = new(150, 13);
    private readonly RingGauge _ramRing = new(150, 13);
    private readonly List<double> _cpu = new();
    private readonly List<double> _ram = new();

    public PerformancePage()
    {
        InitializeComponent();
        CpuHost.Children.Add(_cpuRing);
        RamHost.Children.Add(_ramRing);
        CpuSpark.Capacity = Keep;
        RamSpark.Capacity = Keep;
        CpuSpark.SetColor(Palette.Col("ZwCpu"));
        RamSpark.SetColor(Palette.Col("ZwRam"));
        ApplyTexts();
    }

    public void ApplyTexts()
    {
        CpuTitle.Text = Lang.T("ui.cpu");
        RamTitle.Text = Lang.T("ui.ram");
        NetTitle.Text = Lang.T("ui.network");
        NetDlTitle.Text = Lang.T("ui.recv");
        NetUlTitle.Text = Lang.T("ui.send");
        CpuLine1.Text = Lang.T("ui.cpu_load");
        CpuLine2.Text = Lang.Tf("ui.cores", Environment.ProcessorCount);
    }

    public void ShowMonitor(MonitorSnapshot s)
    {
        Push(_cpu, s.CpuPercent);
        Push(_ram, s.RamPercent);

        string cpuText = Math.Round(s.CpuPercent).ToString("0", Lang.Culture) + " %";
        string ramText = Math.Round(s.RamPercent).ToString("0", Lang.Culture) + " %";
        _cpuRing.Set(s.CpuPercent, cpuText, "", Palette.LoadBrush(s.CpuPercent));
        _ramRing.Set(s.RamPercent, ramText, "", Palette.LoadBrush(s.RamPercent));
        CpuSpark.SetData(_cpu, 100);
        RamSpark.SetData(_ram, 100);
        RamLine1.Text = Lang.T("ui.ram_used");
        RamLine2.Text = Fmt.Bytes(s.RamUsedBytes) + " / " + Fmt.Bytes(s.RamTotalBytes);

        NetDl.Text = Units.FormatMbps(s.DlMbps, Lang.Culture);
        NetUl.Text = Units.FormatMbps(s.UlMbps, Lang.Culture);
        NetAdapter.Text = Lang.Tf("tip.net", s.AdapterName.Length > 0 ? s.AdapterName : Lang.T("tip.net_none"));
        NetLink.Text = Lang.Tf("tip.link", Fmt.Link(s.LinkMbps));
        NetTotal.Text = Lang.Tf("tip.total", Fmt.Bytes(s.TotalRxBytes), Fmt.Bytes(s.TotalTxBytes));
    }

    private static void Push(List<double> list, double v)
    {
        list.Add(v);
        while (list.Count > Keep) list.RemoveAt(0);
    }
}
