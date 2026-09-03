using System;
using Fidibo_UWP.Services.Auth;
using Fidibo_UWP.Views.Auth;
using Fidibo_UWP.Views.Library;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Fidibo_UWP
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    sealed partial class App : Application
    {
        public App()
        {
            this.InitializeComponent();
            this.Suspending += OnSuspending;
        }

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            Frame rootFrame = Window.Current.Content as Frame;

            if (rootFrame == null)
            {
                rootFrame = new Frame();
                rootFrame.NavigationFailed += OnNavigationFailed;

                if (e.PreviousExecutionState == ApplicationExecutionState.Terminated)
                {
                    // Session is restored from local settings below.
                }

                Window.Current.Content = rootFrame;
            }

            if (e.PrelaunchActivated == false)
            {
                if (rootFrame.Content == null)
                {
                    if (AuthService.Current.TryRestoreSession())
                    {
                        rootFrame.Navigate(typeof(LibraryPage), AuthService.Current.CurrentSession);
                    }
                    else
                    {
                        rootFrame.Navigate(typeof(LoginStartPage), e.Arguments);
                    }
                }

                Window.Current.Activate();
            }
        }

        void OnNavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            throw new Exception("Failed to load Page " + e.SourcePageType.FullName);
        }

        private async void OnSuspending(object sender, SuspendingEventArgs e)
        {
            var deferral = e.SuspendingOperation.GetDeferral();
            try
            {
                Services.Player.FidiboPlayer.Current.SaveProgress();
                await Services.Player.OfflineAudioService.Current.FlushAsync();
            }
            catch
            {
                // Best-effort persistence on suspend.
            }

            deferral.Complete();
        }
    }
}
