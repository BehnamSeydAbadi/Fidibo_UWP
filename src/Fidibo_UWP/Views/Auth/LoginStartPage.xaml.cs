using System;
using System.Text.RegularExpressions;
using Fidibo_UWP.Services.Api;
using Fidibo_UWP.Services.Auth;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Fidibo_UWP.Views.Auth
{
    public sealed partial class LoginStartPage : Page
    {
        private static readonly Regex PhoneRegex = new Regex(@"^09\d{9}$", RegexOptions.Compiled);

        public LoginStartPage()
        {
            this.InitializeComponent();
        }

        private void PhoneTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            PhoneErrorText.Visibility = Visibility.Collapsed;
            StatusText.Visibility = Visibility.Collapsed;
        }

        private async void ContinueButton_Click(object sender, RoutedEventArgs e)
        {
            if (TermsCheckBox.IsChecked != true)
            {
                ShowStatus("برای ادامه، قوانین استفاده را بپذیرید.");
                return;
            }

            var phone = (PhoneTextBox.Text ?? string.Empty).Trim();
            if (!PhoneRegex.IsMatch(phone))
            {
                PhoneErrorText.Visibility = Visibility.Visible;
                return;
            }

            ContinueButton.IsEnabled = false;
            try
            {
                // Same prepare endpoint used by the web app for phone/email usernames.
                await AuthService.Current.PrepareLoginAsync(phone);
                ShowStatus("کد تأیید برای این شماره آماده شد. ورود با OTP به‌زودی اضافه می‌شود. فعلاً از ورود با ایمیل استفاده کنید.");
            }
            catch (FidiboApiException ex)
            {
                ShowStatus(string.IsNullOrWhiteSpace(ex.Message)
                    ? "ارسال کد ناموفق بود."
                    : ex.Message);
            }
            catch (Exception)
            {
                ShowStatus("خطا در ارتباط با سرور. دوباره تلاش کنید.");
            }
            finally
            {
                ContinueButton.IsEnabled = true;
            }
        }

        private void EmailButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(LoginEmailPage));
        }

        private void GoogleButton_Click(object sender, RoutedEventArgs e)
        {
            ShowStatus("ورود با گوگل در نسخه بعدی اضافه می‌شود.");
        }

        private void ShowStatus(string message)
        {
            StatusText.Text = message;
            StatusText.Visibility = Visibility.Visible;
        }
    }
}
