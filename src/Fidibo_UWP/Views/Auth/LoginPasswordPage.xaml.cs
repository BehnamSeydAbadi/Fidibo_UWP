using System;
using System.Text.RegularExpressions;
using Fidibo_UWP.Models.Auth;
using Fidibo_UWP.Services.Api;
using Fidibo_UWP.Services.Auth;
using Fidibo_UWP.Views.Library;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace Fidibo_UWP.Views.Auth
{
    public sealed partial class LoginPasswordPage : Page
    {
        private static readonly Regex PasswordRegex = new Regex(
            @"^[A-Za-z-\d\s(_@$!%*#?&)]{8,32}$",
            RegexOptions.Compiled);

        private LoginFlowContext _flow;

        public LoginPasswordPage()
        {
            this.InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            _flow = e.Parameter as LoginFlowContext;
            if (_flow == null)
            {
                var email = e.Parameter as string;
                if (!string.IsNullOrWhiteSpace(email))
                {
                    _flow = LoginFlowContext.ForEmail(email);
                }
            }

            EmailDisplayText.Text = _flow != null ? (_flow.Username ?? string.Empty) : string.Empty;
        }

        private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            PasswordErrorText.Visibility = Visibility.Collapsed;
        }

        private void PasswordBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                ContinueButton_Click(ContinueButton, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        private async void ContinueButton_Click(object sender, RoutedEventArgs e)
        {
            if (_flow == null || string.IsNullOrWhiteSpace(_flow.Username))
            {
                ShowError("ایمیل مشخص نیست. لطفاً دوباره وارد شوید.");
                return;
            }

            var password = PasswordBox.Password ?? string.Empty;
            if (!PasswordRegex.IsMatch(password))
            {
                ShowError("رمز باید حداقل شامل 8 کاراکتر انگلیسی باشد");
                return;
            }

            SetBusy(true);
            try
            {
                var session = await AuthService.Current.LoginWithPasswordAsync(_flow.Username, password);
                Frame.Navigate(typeof(LibraryPage), session);
                Frame.BackStack.Clear();
            }
            catch (FidiboApiException ex)
            {
                ShowError(GetFriendlyError(ex));
            }
            catch (Exception)
            {
                ShowError("خطا در ارتباط با سرور. دوباره تلاش کنید.");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ForgotPasswordButton_Click(object sender, RoutedEventArgs e)
        {
            ShowError("بازیابی رمز ورود به‌زودی اضافه می‌شود.");
        }

        private void EditEmailButton_Click(object sender, RoutedEventArgs e)
        {
            GoBackToEmail();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            GoBackToEmail();
        }

        private void GoBackToEmail()
        {
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
            else
            {
                Frame.Navigate(typeof(LoginEmailPage));
            }
        }

        private void ShowError(string message)
        {
            PasswordErrorText.Text = message;
            PasswordErrorText.Visibility = Visibility.Visible;
        }

        private static string GetFriendlyError(FidiboApiException ex)
        {
            if (ex == null || string.IsNullOrWhiteSpace(ex.Message))
            {
                return "ایمیل یا رمز عبور اشتباه است.";
            }

            return ex.Message;
        }

        private void SetBusy(bool isBusy)
        {
            ContinueButton.IsEnabled = !isBusy;
            PasswordBox.IsEnabled = !isBusy;
            BusyRing.IsActive = isBusy;
            BusyRing.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
