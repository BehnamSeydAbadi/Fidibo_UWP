namespace Fidibo_UWP.Models.Auth
{
    /// <summary>
    /// UI navigation state passed between login pages.
    /// </summary>
    public sealed class LoginFlowContext
    {
        public string Username { get; set; }

        /// <summary>
        /// email | phone | google
        /// </summary>
        public string Method { get; set; }

        public LoginPrepareResult PrepareResult { get; set; }

        public static LoginFlowContext ForEmail(string email)
        {
            return new LoginFlowContext
            {
                Username = email,
                Method = "email"
            };
        }

        public static LoginFlowContext ForPhone(string phone)
        {
            return new LoginFlowContext
            {
                Username = phone,
                Method = "phone"
            };
        }
    }
}
