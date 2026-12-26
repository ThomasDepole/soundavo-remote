namespace SoundavoRemote.Services
{
    /// <summary>Lets an open fullscreen view take the Android back button before the web view does.</summary>
    public class BackButtonService
    {
        private Action? _handler;

        public event Action? HandlerChanged;

        public Action? Handler
        {
            get => _handler;
            set
            {
                _handler = value;
                HandlerChanged?.Invoke();
            }
        }

        public bool TryHandle()
        {
            if (Handler == null)
                return false;

            Handler();
            return true;
        }
    }
}
