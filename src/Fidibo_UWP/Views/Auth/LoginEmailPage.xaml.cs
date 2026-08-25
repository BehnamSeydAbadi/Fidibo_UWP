using System;
using System.Text.RegularExpressions;
using Fidibo_UWP.Models.Auth;
using Fidibo_UWP.Services.Api;
using Fidibo_UWP.Services.Auth;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace Fidibo_UWP.Views.Auth
{
    public sealed partial class LoginEmailPage : Page
    {
        // Same pattern used by the Fidibo web client for email validation.
        private static readonly Regex EmailRegex = new Regex(
            @"^(?:[a-z0-9!#$%&'*+/=?^_`{|}~-]+(?:\.[a-z0-9!#$%&'*+/=?^_`{|}~-]+)*|""(?:[\x01-\x08\x0b\x0c\x0e-\x1f\x21\x23-\x5b\x5d-\x7f]|\\[\x01-\x09\x0b\x0c\x0e-\x7f])*"")@(?:(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z0-9](?:[a-z0-9-]*[a-z0-9])?|\[(?:(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.){3}(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?|[a-z0-9-]*[a-z0-9]:(?:[\x01-\x08\x0b\x0c\x0e-\x1f\x21-\x5a\x53-\x7f]|\\[\x01-\x09\x0b\x0c\x0e-\x7f])+)\])$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public LoginEmailPage()
        {
            this.InitializeComponent();
        }

        private void EmailTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            EmailErrorText.Visibility = Visibility.Collapsed;
        }

        private void EmailTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                ContinueButton_Click(ContinueButton, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        private async void ContinueButton_Click(object sender, RoutedEventArgs e)
        {
            if (TermsCheckBox.IsChecked != true)
            {
                ShowError("برای ادامه، قوانین استفاده را بپذیرید.");
                return;
            }

            var email = (EmailTextBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(email) || !EmailRegex.IsMatch(email))
            {
                ShowError("ایمیل وارد شده معتبر نمی‌باشد");
                return;
            }

            SetBusy(true);
            try
            {
                var prepareResult = await AuthService.Current.PrepareLoginAsync(email);

                var context = LoginFlowContext.ForEmail(email);
                context.PrepareResult = prepareResult;

                Frame.Navigate(typeof(LoginPasswordPage), context);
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

        private void PhoneButton_Click(object sender, RoutedEventArgs e)
        {
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
            else
            {
                Frame.Navigate(typeof(LoginStartPage));
            }
        }

        private void GoogleButton_Click(object sender, RoutedEventArgs e)
        {
            ShowError("ورود با گوگل در نسخه بعدی اضافه می‌شود.");
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
            else
            {
                Frame.Navigate(typeof(LoginStartPage));
            }
        }

        private void ShowError(string message)
        {
            EmailErrorText.Text = message;
            EmailErrorText.Visibility = Visibility.Visible;
        }

        private static string GetFriendlyError(FidiboApiException ex)
        {
            if (ex == null || string.IsNullOrWhiteSpace(ex.Message))
            {
                return "ورود با ایمیل ناموفق بود.";
            }

            return ex.Message;
        }

        private void SetBusy(bool isBusy)
        {
            ContinueButton.IsEnabled = !isBusy;
            EmailTextBox.IsEnabled = !isBusy;
            BusyRing.IsActive = isBusy;
            BusyRing.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
