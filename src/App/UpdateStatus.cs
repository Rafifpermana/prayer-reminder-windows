using System;

namespace PengingatSholat
{
    public enum UpdateState
    {
        None,
        Available,
        Downloading,
        AfterAdhan,
        Installing,
        Failed,
    }

    // Keadaan pembaruan saat ini, beserta tulisannya di layar
    public class UpdateStatus
    {
        public const string LinkText = "Get it from GitHub";

        public UpdateState State { get; set; }
        public Version Version { get; set; }
        public int Percent { get; set; }

        public bool CanStart
        {
            get { return State == UpdateState.Available || State == UpdateState.Failed; }
        }

        public string ButtonText
        {
            get { return State == UpdateState.Failed ? "Try again" : "Update"; }
        }

        public string Text
        {
            get
            {
                switch (State)
                {
                    case UpdateState.Available:
                        return "Version " + Version + " is available";
                    case UpdateState.Downloading:
                        return "Downloading version " + Version + ", " + Percent + "%";
                    case UpdateState.AfterAdhan:
                        return "Downloaded. It will install after the adhan.";
                    case UpdateState.Installing:
                        return "Installing. The app will close and reopen.";
                    case UpdateState.Failed:
                        return "The update failed. " + LinkText;
                    default:
                        return "";
                }
            }
        }
    }
}
