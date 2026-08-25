using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Auth;
using Fidibo_UWP.Models.Device;
using Fidibo_UWP.Models.Flex;
using Fidibo_UWP.Models.Library;
using Fidibo_UWP.Models.Playback;

namespace Fidibo_UWP.Services.Api
{
    public interface IFidiboApiClient
    {
        void SetDeviceUuid(string deviceUuid);

        void SetAccessToken(string tokenType, string accessToken);

        void ClearAccessToken();

        Task<AppInitResult> GetAppInitAsync(CancellationToken cancellationToken = default(CancellationToken));

        Task<RegisteredDevice> RegisterDeviceAsync(
            RegisterDeviceRequest request,
            CancellationToken cancellationToken = default(CancellationToken));

        Task<LoginPrepareResult> PrepareLoginAsync(
            string username,
            CancellationToken cancellationToken = default(CancellationToken));

        Task<AuthTokenResult> LoginWithPasswordAsync(
            string username,
            string password,
            CancellationToken cancellationToken = default(CancellationToken));

        Task<AuthTokenResult> LoginWithOtpAsync(
            string username,
            string otpCode,
            CancellationToken cancellationToken = default(CancellationToken));

        Task<AuthTokenResult> RefreshTokenAsync(
            string refreshToken,
            CancellationToken cancellationToken = default(CancellationToken));

        Task UpdateSignupProfileAsync(
            SignupProfileRequest request,
            CancellationToken cancellationToken = default(CancellationToken));

        Task LogoutAsync(CancellationToken cancellationToken = default(CancellationToken));

        Task<LibraryBooksPage> GetLibraryBooksAsync(
            LibraryBooksQuery query,
            CancellationToken cancellationToken = default(CancellationToken));

        Task<ContentReceiveResult> ReceiveContentAsync(
            string contentUuid,
            bool isSample = false,
            CancellationToken cancellationToken = default(CancellationToken));

        Task<AudiobookPlaylistResult> GetAudiobookPlaylistAsync(
            string contentUuid,
            CancellationToken cancellationToken = default(CancellationToken));

        Task<AudiobookStreamResult> GetAudiobookStreamAsync(
            string contentUuid,
            string episodeUuid,
            CancellationToken cancellationToken = default(CancellationToken));
    }
}
