using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fidibo_UWP.Models.Auth;
using Fidibo_UWP.Models.Common;
using Fidibo_UWP.Models.Device;
using Fidibo_UWP.Models.Flex;
using Fidibo_UWP.Models.Library;
using Fidibo_UWP.Models.Playback;

namespace Fidibo_UWP.Services.Api
{
    /// <summary>
    /// HTTP client for https://api.fidibo.com (same surface as the Fidibo web app).
    /// </summary>
    public sealed class FidiboApiClient : IFidiboApiClient, IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;

        private string _deviceUuid;
        private string _authorizationHeader;

        public FidiboApiClient()
            : this(CreateDefaultHttpClient(), true)
        {
        }

        public FidiboApiClient(HttpClient httpClient)
            : this(httpClient, false)
        {
        }

        private FidiboApiClient(HttpClient httpClient, bool ownsHttpClient)
        {
            if (httpClient == null)
            {
                throw new ArgumentNullException(nameof(httpClient));
            }

            _httpClient = httpClient;
            _ownsHttpClient = ownsHttpClient;

            if (_httpClient.BaseAddress == null)
            {
                _httpClient.BaseAddress = new Uri(FidiboEndpoints.BaseUrl);
            }
        }

        public void SetDeviceUuid(string deviceUuid)
        {
            _deviceUuid = deviceUuid;
        }

        public void SetAccessToken(string tokenType, string accessToken)
        {
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                ClearAccessToken();
                return;
            }

            var type = string.IsNullOrWhiteSpace(tokenType) ? "Bearer" : tokenType.Trim();
            _authorizationHeader = type + " " + accessToken;
        }

        public void ClearAccessToken()
        {
            _authorizationHeader = null;
        }

        public Task<AppInitResult> GetAppInitAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendAndReadFirstResultAsync<AppInitResult>(
                HttpMethod.Get,
                FidiboEndpoints.AppInit,
                null,
                cancellationToken);
        }

        public Task<RegisteredDevice> RegisterDeviceAsync(
            RegisterDeviceRequest request,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            return SendAndReadFirstResultAsync<RegisteredDevice>(
                HttpMethod.Post,
                FidiboEndpoints.RegisterDevice,
                request,
                cancellationToken);
        }

        public Task<LoginPrepareResult> PrepareLoginAsync(
            string username,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            EnsureNotEmpty(username, nameof(username));

            return SendAndReadFirstResultAsync<LoginPrepareResult>(
                HttpMethod.Post,
                FidiboEndpoints.LoginPrepare,
                new LoginPrepareRequest(username),
                cancellationToken);
        }

        public Task<AuthTokenResult> LoginWithPasswordAsync(
            string username,
            string password,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            EnsureNotEmpty(username, nameof(username));
            EnsureNotEmpty(password, nameof(password));

            return SendAndReadFirstResultAsync<AuthTokenResult>(
                HttpMethod.Post,
                FidiboEndpoints.LoginPassword,
                new LoginPasswordRequest(username, password),
                cancellationToken);
        }

        public Task<AuthTokenResult> LoginWithOtpAsync(
            string username,
            string otpCode,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            EnsureNotEmpty(username, nameof(username));
            EnsureNotEmpty(otpCode, nameof(otpCode));

            return SendAndReadFirstResultAsync<AuthTokenResult>(
                HttpMethod.Post,
                FidiboEndpoints.LoginOtp,
                new LoginOtpRequest(username, otpCode),
                cancellationToken);
        }

        public Task<AuthTokenResult> RefreshTokenAsync(
            string refreshToken,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            EnsureNotEmpty(refreshToken, nameof(refreshToken));

            return SendAndReadFirstResultAsync<AuthTokenResult>(
                HttpMethod.Post,
                FidiboEndpoints.RefreshToken,
                new RefreshTokenRequest(refreshToken),
                cancellationToken);
        }

        public async Task UpdateSignupProfileAsync(
            SignupProfileRequest request,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            await SendRawAsync(HttpMethod.Put, FidiboEndpoints.Signup, request, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task LogoutAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            await SendRawAsync(HttpMethod.Post, FidiboEndpoints.Logout, null, cancellationToken)
                .ConfigureAwait(false);

            ClearAccessToken();
        }

        public async Task<LibraryBooksPage> GetLibraryBooksAsync(
            LibraryBooksQuery query,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (query == null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            var relativeUrl = FidiboEndpoints.UserLibrary + query.ToQueryString();
            var responseText = await SendRawAsync(HttpMethod.Get, relativeUrl, null, cancellationToken)
                .ConfigureAwait(false);

            return ParseLibraryBooksPage(responseText, query);
        }

        public Task<ContentReceiveResult> ReceiveContentAsync(
            string contentUuid,
            bool isSample = false,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            EnsureNotEmpty(contentUuid, nameof(contentUuid));

            return SendAndReadFirstResultAsync<ContentReceiveResult>(
                HttpMethod.Get,
                FidiboEndpoints.ContentReceive(contentUuid, isSample),
                null,
                cancellationToken);
        }

        public Task<AudiobookPlaylistResult> GetAudiobookPlaylistAsync(
            string contentUuid,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            EnsureNotEmpty(contentUuid, nameof(contentUuid));

            return SendAndReadFirstResultAsync<AudiobookPlaylistResult>(
                HttpMethod.Get,
                FidiboEndpoints.ContentPlaylist(contentUuid),
                null,
                cancellationToken);
        }

        public Task<AudiobookStreamResult> GetAudiobookStreamAsync(
            string contentUuid,
            string episodeUuid,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            EnsureNotEmpty(contentUuid, nameof(contentUuid));
            EnsureNotEmpty(episodeUuid, nameof(episodeUuid));

            return SendAndReadFirstResultAsync<AudiobookStreamResult>(
                HttpMethod.Get,
                FidiboEndpoints.ContentEpisodeStream(contentUuid, episodeUuid),
                null,
                cancellationToken);
        }

        public void Dispose()
        {
            if (_ownsHttpClient)
            {
                _httpClient.Dispose();
            }
        }

        private static LibraryBooksPage ParseLibraryBooksPage(string responseText, LibraryBooksQuery query)
        {
            var page = new LibraryBooksPage
            {
                Offset = query.Offset,
                Limit = query.Limit
            };

            if (string.IsNullOrWhiteSpace(responseText))
            {
                return page;
            }

            try
            {
                var envelope = JsonUtil.Deserialize<ApiEnvelope<LibraryResultBucket>>(responseText);
                if (envelope == null || envelope.Data == null)
                {
                    return page;
                }

                if (envelope.Data.Total.HasValue)
                {
                    page.Total = envelope.Data.Total.Value;
                }

                var bucket = envelope.Data.GetFirstResult();
                if (bucket != null && bucket.Items != null)
                {
                    page.Items = bucket.Items;
                }

                return page;
            }
            catch (Exception ex)
            {
                throw new FidiboApiException("Failed to parse library response.", ex);
            }
        }

        private async Task<TResult> SendAndReadFirstResultAsync<TResult>(
            HttpMethod method,
            string relativeUrl,
            object body,
            CancellationToken cancellationToken)
        {
            var responseText = await SendRawAsync(method, relativeUrl, body, cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(responseText))
            {
                return default(TResult);
            }

            try
            {
                var envelope = JsonUtil.Deserialize<ApiEnvelope<TResult>>(responseText);
                if (envelope != null && envelope.Data != null)
                {
                    if (envelope.Data.Result != null && envelope.Data.Result.Count > 0)
                    {
                        return envelope.Data.GetFirstResult();
                    }

                    return default(TResult);
                }

                return JsonUtil.Deserialize<TResult>(responseText);
            }
            catch (Exception ex)
            {
                throw new FidiboApiException("Failed to parse Fidibo API response.", ex);
            }
        }

        private async Task<string> SendRawAsync(
            HttpMethod method,
            string relativeUrl,
            object body,
            CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(method, relativeUrl))
            {
                ApplyHeaders(request);

                if (body != null)
                {
                    var json = JsonUtil.Serialize(body);
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                }

                HttpResponseMessage response;
                try
                {
                    response = await _httpClient
                        .SendAsync(request, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new FidiboApiException("Network request to Fidibo API failed.", ex);
                }

                using (response)
                {
                    var responseText = await response.Content
                        .ReadAsStringAsync()
                        .ConfigureAwait(false);

                    if (!response.IsSuccessStatusCode)
                    {
                        throw CreateApiException(response, responseText);
                    }

                    return responseText;
                }
            }
        }

        private void ApplyHeaders(HttpRequestMessage request)
        {
            request.Headers.Accept.Clear();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            if (!string.IsNullOrWhiteSpace(_authorizationHeader))
            {
                request.Headers.TryAddWithoutValidation("Authorization", _authorizationHeader);
            }

            if (!string.IsNullOrWhiteSpace(_deviceUuid))
            {
                request.Headers.TryAddWithoutValidation("Device-Uuid", _deviceUuid);
            }
        }

        private static FidiboApiException CreateApiException(HttpResponseMessage response, string responseText)
        {
            var message = TryReadErrorMessage(responseText)
                ?? ("Fidibo API returned HTTP " + (int)response.StatusCode + ".");

            return new FidiboApiException(message, response.StatusCode, responseText);
        }

        private static string TryReadErrorMessage(string responseText)
        {
            if (string.IsNullOrWhiteSpace(responseText))
            {
                return null;
            }

            try
            {
                var error = JsonUtil.Deserialize<ApiErrorPayload>(responseText);
                if (error != null)
                {
                    var direct = error.GetDisplayMessage();
                    if (!string.IsNullOrWhiteSpace(direct))
                    {
                        return direct;
                    }
                }

                var envelope = JsonUtil.Deserialize<ApiEnvelope<ApiErrorPayload>>(responseText);
                if (envelope != null && envelope.Data != null)
                {
                    var nested = envelope.Data.GetFirstResult();
                    if (nested != null)
                    {
                        return nested.GetDisplayMessage();
                    }
                }
            }
            catch
            {
                // Keep a generic HTTP error message when the body is not JSON.
            }

            return null;
        }

        private static HttpClient CreateDefaultHttpClient()
        {
            var client = new HttpClient
            {
                BaseAddress = new Uri(FidiboEndpoints.BaseUrl),
                Timeout = TimeSpan.FromSeconds(30)
            };

            client.DefaultRequestHeaders.UserAgent.ParseAdd("FidiboUWP/1.0");
            return client;
        }

        private static void EnsureNotEmpty(string value, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Value cannot be empty.", paramName);
            }
        }
    }
}
