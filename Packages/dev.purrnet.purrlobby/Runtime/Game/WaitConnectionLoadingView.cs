using PurrNet.Transports;
using PurrNet.UI;
using UnityEngine;

namespace PurrNet.Lobby
{
    public class WaitConnectionLoadingView : MonoBehaviour
    {
        [SerializeField] private ViewStack _stack;

        private FullScreenLoadingView _loadingScreen;

        private void OnEnable()
        {
            NetworkManager.onAnyClientConnectionState += OnConnectionStateEvent;
            if (!NetworkManager.isClientStatic)
            {
                _loadingScreen = _stack.Push<FullScreenLoadingView>();
                _loadingScreen.Setup("Connecting...");
            }
        }

        private void OnDisable()
        {
            NetworkManager.onAnyClientConnectionState -= OnConnectionStateEvent;
            CloseLoadingView();
        }

        private void OnConnectionStateEvent(ConnectionState conn)
        {
            if (!_loadingScreen)
                return;

            _loadingScreen.Setup($"{conn}...");

            if (conn == ConnectionState.Connected)
                CloseLoadingView();
        }

        private void CloseLoadingView()
        {
            if (_stack && _loadingScreen)
                _stack.Pop(_loadingScreen);
            _loadingScreen = null;
        }
    }
}
