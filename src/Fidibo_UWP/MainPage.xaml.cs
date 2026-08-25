using System;
using Fidibo_UWP.Models.Session;
using Fidibo_UWP.Services.Auth;
using Fidibo_UWP.Views.Auth;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Fidibo_UWP
{
    public sealed partial class MainPage : Page
    {
        public MainPage()
        {
            this.InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            var session = e.Parameter as UserSession ?? AuthService.Current.CurrentSession;
            if (session != null && !string.IsNullOrWhiteSpace(session.UserUuid))
            {
                WelcomeText.Text = "شناسه کاربری: " + session.UserUuid;
            }
            else
            {
                WelcomeText.Text = "به کتابخانه فیدیبو خوش آمدید.";
            }
        }

        private async void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await AuthService.Current.LogoutAsync();
            }
            catch (Exception)
            {
                AuthService.Current.ClearLocalSession();
            }

            Frame.Navigate(typeof(LoginStartPage));
            Frame.BackStack.Clear();
        }
    }
}
