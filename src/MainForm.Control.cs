namespace Aura
{
    // The local control API (Settings → Minecraft / local control API): started, stopped and moved to
    // another port right away when the setting changes.
    sealed partial class MainForm
    {
        ControlApi control;

        public string ControlStatus => control == null ? "Off" : control.Status;

        public void ApplyControlApi()
        {
            control?.Dispose(); control = null;
            if (Prefs.ControlApi)
            {
                if (!ControlApi.PortOk(Prefs.ControlPort)) Prefs.ControlPort = ControlApi.DefaultPort;
                control = new ControlApi(this, Prefs.ControlPort);
            }
            Page?.Invalidate();
        }
    }
}
