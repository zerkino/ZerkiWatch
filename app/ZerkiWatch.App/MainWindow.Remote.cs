using System;
using System.IO;
using System.Threading.Tasks;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Platform;
using ZerkiWatch.Core.Remote;

namespace ZerkiWatch;

/// <summary>
/// The iPhone remote: made here from what the program already has (the switch of the network, the measures, the history), started with the program unless the person
/// turned it off, and stopped when the program ends. The demo has a certificate authority, a password and a firewall of its own that touch nothing outside its temporary folder.
/// </summary>
public sealed partial class MainWindow
{
    private readonly RemoteController _remote;
    private bool _remoteWanted;
    private bool _remoteGone;   // set when the window closes: the remote still stops, but the tab is not drawn again
    private Task _remoteWork = Task.CompletedTask;

    private RemoteController CreateRemote()
    {
        bool demo = _options.Demo;
        string dir = demo ? Path.Combine(Path.GetTempPath(), "ZerkiWatch-demo") : AppInfo.ConfigDir;
        var pin = new PinStore(dir);
        if (demo) pin.Set("123456");   // always the same one, so that the screenshots can be compared
        var services = new RemoteServices
        {
            Mode = _mode,
            Snapshot = () => _monitor.Latest,
            History = _history,
            Totals = _appTotals,
            Pin = pin,
            Power = demo ? new FakePowerActions() : new WindowsPowerActions(),
        };
        ICaKeeper keeper = demo ? new FileCa(dir) : new MachineStoreCa();
        IRemoteFirewall firewall = demo ? new NoRemoteFirewall() : new WindowsRemoteFirewall();
        return new RemoteController(services, keeper, firewall, _options.RemotePort);
    }

    /// <summary>Starting and stopping go one after the other (the firewall rule of a stop must not remove the one that a new start has just made).</summary>
    private void RemoteDo(Func<Task> work)
    {
        _remoteWork = _remoteWork.ContinueWith(async _ =>
        {
            try { await work(); }
            catch (Exception ex) { AppLog.Error("remote", ex); }
        }, TaskScheduler.Default).Unwrap();
    }

    /// <summary>The switch of the iPhone tab: the choice is kept for the next start.</summary>
    private void SetRemoteWanted(bool on)
    {
        if (on != _remoteWanted)
        {
            _remoteWanted = on;
            SaveSetting("Remote", on ? "1" : "0");
            if (on) RemoteDo(() => _remote.StartAsync());
            else RemoteDo(() => Task.Run(_remote.Stop));
        }
        RefreshRemote();
    }

    private void RefreshRemote()
    {
        if (_remoteGone) return;   // the window is closing: nothing left to show
        try { RemoteView.Refresh(_remoteWanted); }
        catch (Exception ex) { AppLog.Error("refresh remote", ex); }
    }
}
