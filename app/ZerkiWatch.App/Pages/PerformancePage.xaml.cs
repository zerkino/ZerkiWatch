using System;
using Microsoft.UI.Xaml.Controls;
using ZerkiWatch.Controls;
using ZerkiWatch.Core.Formatting;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch;

/// <summary>The Performance tab: processor, memory, graphics card, network and disks in detail.</summary>
public sealed partial class PerformancePage : UserControl
{
    private const int Keep = 60;
    private readonly RingGauge _cpuRing = new(112, 10);
    private readonly RingGauge _ramRing = new(112, 10);
    private readonly RingGauge _gpuRing = new(112, 10);
    private readonly DiskList _disks = new();

    public PerformancePage()
    {
        InitializeComponent();
        CpuHost.Children.Add(_cpuRing);
        RamHost.Children.Add(_ramRing);
        GpuHost.Children.Add(_gpuRing);
        DiskHost.Children.Add(_disks);
        CpuSpark.Capacity = Keep;
        RamSpark.Capacity = Keep;
        GpuSpark.Capacity = Keep;
        CpuSpark.SetColor(Palette.Col("ZwCpu"));
        RamSpark.SetColor(Palette.Col("ZwRam"));
        GpuSpark.SetColor(Palette.Col("ZwGpu"));
        ApplyTexts();
    }

    public void ApplyTexts()
    {
        CpuTitle.Text = Lang.T("ui.cpu");
        RamTitle.Text = Lang.T("ui.ram");
        GpuTitle.Text = "GPU";
        NetTitle.Text = Lang.T("ui.network");
        DiskTitle.Text = Lang.T("ui.disks");
        NetDlTitle.Text = Lang.T("ui.recv");
        NetUlTitle.Text = Lang.T("ui.send");
        CpuLine1.Text = Lang.T("ui.cpu_load");
        CpuLine2.Text = Lang.Tf("ui.cores", Environment.ProcessorCount);
    }

    public void ShowMonitor(MonitorSnapshot s)
    {
        string cpuText = Math.Round(s.CpuPercent).ToString("0", Lang.Culture) + " %";
        string ramText = Math.Round(s.RamPercent).ToString("0", Lang.Culture) + " %";
        _cpuRing.Set(s.CpuPercent, cpuText, "", Palette.LoadBrush(s.CpuPercent));
        _ramRing.Set(s.RamPercent, ramText, "", Palette.LoadBrush(s.RamPercent));
        CpuSpark.SetData(s.HistCpu, 100);
        RamSpark.SetData(s.HistRam, 100);
        RamLine1.Text = Lang.T("ui.ram_used");
        RamLine2.Text = Fmt.Bytes(s.RamUsedBytes) + " / " + Fmt.Bytes(s.RamTotalBytes);

        HardwareSample hw = s.Hardware;
        if (hw.GpuAvailable)
            _gpuRing.Set(hw.GpuPercent, Math.Round(hw.GpuPercent).ToString("0", Lang.Culture) + " %", "", Palette.LoadBrush(hw.GpuPercent));
        else
            _gpuRing.Set(0, "--", "", Palette.Brush("ZwMuted"));
        GpuSpark.SetData(s.HistGpu, 100);
        GpuLine1.Text = hw.GpuName.Length > 0 ? hw.GpuName : Lang.T("ui.gpu_default");
        GpuLine2.Text = hw.VramTotalBytes > 0
            ? Lang.Tf("ui.vram", Fmt.Bytes(hw.VramUsedBytes), Fmt.Bytes(hw.VramTotalBytes))
            : Lang.T(hw.GpuAvailable ? "ui.gpu_load" : "ui.gpu_nocounter");

        _disks.SetDisks(hw.Disks, Lang.T("ui.nodisk"));

        NetDl.Text = Units.FormatMbps(s.DlMbps, Lang.Culture);
        NetUl.Text = Units.FormatMbps(s.UlMbps, Lang.Culture);
        NetAdapter.Text = Lang.Tf("tip.net", s.AdapterName.Length > 0 ? s.AdapterName : Lang.T("tip.net_none"));
        NetLink.Text = Lang.Tf("tip.link", Fmt.Link(s.LinkMbps));
        NetTotal.Text = Lang.Tf("tip.total", Fmt.Bytes(s.TotalRxBytes), Fmt.Bytes(s.TotalTxBytes));
    }
}
