using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using VS_LOAN.Core.Entity;
using VS_LOAN.Core.Entity.Model;

namespace HttpClientService
{
    public sealed class ShbFinanceClient : IDisposable
    {
        private const long MinimumTokenLifetime = 3600;
        private const long MaximumTokenLifetime = 922337203685477;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly Uri _baseUri;

        static ShbFinanceClient()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }

        public ShbFinanceClient(string baseUrl, HttpClient httpClient = null)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                throw new ArgumentException("A SHB Finance base URL is required.", "baseUrl");

            Uri parsedBaseUri;
            if (!Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out parsedBaseUri)
                || (parsedBaseUri.Scheme != Uri.UriSchemeHttps && parsedBaseUri.Scheme != Uri.UriSchemeHttp))
                throw new ArgumentException("The SHB Finance base URL must be an absolute HTTP or HTTPS URL.", "baseUrl");

            _baseUri = parsedBaseUri;
            _ownsHttpClient = httpClient == null;
            _httpClient = httpClient ?? new HttpClient { Timeout = RequestTimeout };
        }

        public async Task<ExternalApiResponseModel<ShbFinanceTokenResponse>> GetAccessTokenAsync(
            string consumerKey, string consumerSecret, long validityPeriod)
        {
            if (string.IsNullOrWhiteSpace(consumerKey))
                throw new ArgumentException("A consumer key is required.", "consumerKey");
            if (string.IsNullOrWhiteSpace(consumerSecret))
                throw new ArgumentException("A consumer secret is required.", "consumerSecret");
            if (validityPeriod < MinimumTokenLifetime || validityPeriod > MaximumTokenLifetime)
                throw new ArgumentOutOfRangeException("validityPeriod", "Token lifetime must be between 3600 and 922337203685477 seconds.");

            var query = "token?grant_type=client_credentials&scope=device_partnerapp&validity_period="
                + validityPeriod.ToString(CultureInfo.InvariantCulture);
            using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseUri, query)))
            {
                var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(consumerKey + ":" + consumerSecret));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
                request.Content = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("timeExpried", validityPeriod.ToString(CultureInfo.InvariantCulture))
                });
                return await SendAsync<ShbFinanceTokenResponse>(request).ConfigureAwait(false);
            }
        }

        public async Task<ExternalApiResponseModel<ShbFinanceApiResponse<ShbFinanceLeadResult>>> SendQualityLeadAsync(
            ShbFinanceLeadRequest lead, string accessToken)
        {
            if (lead == null)
                throw new ArgumentNullException("lead");
            if (string.IsNullOrWhiteSpace(accessToken))
                throw new ArgumentException("A bearer access token is required.", "accessToken");
            if (string.IsNullOrWhiteSpace(lead.FlowName))
                lead.FlowName = "telesale";
            ValidateLead(lead);

            var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseUri, "crm/ts/v1/sendtql"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Content = new StringContent(JsonConvert.SerializeObject(lead, CreateJsonSettings()), Encoding.UTF8, "application/json");
            using (request)
                return await SendAsync<ShbFinanceApiResponse<ShbFinanceLeadResult>>(request).ConfigureAwait(false);
        }

        public async Task<ExternalApiResponseModel<ShbFinanceApiResponse<ShbFinanceLeadStatus>>> TrackLeadAsync(
            string leadId, string accessToken)
        {
            if (string.IsNullOrWhiteSpace(leadId) || !Regex.IsMatch(leadId, "^[0-9]+$"))
                throw new ArgumentException("Lead ID must contain digits only.", "leadId");
            if (string.IsNullOrWhiteSpace(accessToken))
                throw new ArgumentException("A bearer access token is required.", "accessToken");

            var request = new HttpRequestMessage(HttpMethod.Get,
                new Uri(_baseUri, "crm/ts/v1/tracklead/" + Uri.EscapeDataString(leadId)));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using (request)
                return await SendAsync<ShbFinanceApiResponse<ShbFinanceLeadStatus>>(request).ConfigureAwait(false);
        }

        public async Task<ExternalApiResponseModel<ShbFinanceLocationResponse>> GetLocationsAsync(
            int type, string code, DateTime dateQuery, string accessToken = null)
        {
            if (type < 1 || type > 3)
                throw new ArgumentOutOfRangeException("type", "Location type must be 1 (province), 2 (district), or 3 (ward).");

            var query = "los/lov/v1/location?type=" + type.ToString(CultureInfo.InvariantCulture)
                + "&code=" + Uri.EscapeDataString(code ?? string.Empty)
                + "&dateQuery=" + Uri.EscapeDataString(dateQuery.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_baseUri, query)))
            {
                if (!string.IsNullOrWhiteSpace(accessToken))
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                return await SendAsync<ShbFinanceLocationResponse>(request).ConfigureAwait(false);
            }
        }

        private async Task<ExternalApiResponseModel<T>> SendAsync<T>(HttpRequestMessage request)
        {
            var startedAt = DateTime.UtcNow;
            var stopwatch = Stopwatch.StartNew();
            var requestBody = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
            var requestHeaders = SerializeHeaders(request);
            try
            {
            using (var response = await _httpClient.SendAsync(request).ConfigureAwait(false))
            {
                var responseBody = response.Content == null
                    ? string.Empty
                    : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                var responseHeaders = SerializeHeaders(response);
                if (string.IsNullOrWhiteSpace(responseBody))
                    return CreateResponse(default(T), response.StatusCode,
                        response.IsSuccessStatusCode ? "The SHB Finance API returned an empty response." : response.ReasonPhrase,
                        request, requestBody, requestHeaders, responseHeaders, responseBody, startedAt, stopwatch);

                try
                {
                    var result = JsonConvert.DeserializeObject<T>(responseBody);
                    return CreateResponse(result, response.StatusCode,
                        response.IsSuccessStatusCode ? null : response.ReasonPhrase,
                        request, requestBody, requestHeaders, responseHeaders, responseBody, startedAt, stopwatch);
                }
                catch (JsonException)
                {
                    try
                    {
                        var errorJson = JObject.Parse(responseBody);
                        var apiError = (string)errorJson["message"] ?? (string)errorJson["error"];
                        var apiPath = (string)errorJson["path"];
                        var detail = string.IsNullOrWhiteSpace(apiPath) ? apiError : apiError + " (" + apiPath + ")";
                        if (!string.IsNullOrWhiteSpace(detail))
                            return CreateResponse(default(T), response.StatusCode,
                                "SHB Finance trả về HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ": " + detail,
                                request, requestBody, requestHeaders, responseHeaders, responseBody, startedAt, stopwatch);
                    }
                    catch (JsonException)
                    {
                    }
                    var preview = Regex.Replace(responseBody, "\\s+", " ").Trim();
                    if (preview.Length > 500)
                        preview = preview.Substring(0, 500);
                    return CreateResponse(default(T), response.StatusCode,
                        "SHB Finance trả về HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture)
                        + " nhưng không trả về JSON: " + preview,
                        request, requestBody, requestHeaders, responseHeaders, responseBody, startedAt, stopwatch);
                }
            }
            }
            catch (TaskCanceledException)
            {
                return CreateResponse(default(T), HttpStatusCode.RequestTimeout,
                    "SHB Finance không phản hồi trong 60 giây. Vui lòng kiểm tra Base URL hoặc thử lại.",
                    request, requestBody, requestHeaders, string.Empty, string.Empty, startedAt, stopwatch);
            }
            catch (HttpRequestException ex)
            {
                return CreateResponse(default(T), HttpStatusCode.ServiceUnavailable,
                    "Không kết nối được SHB Finance: " + ex.Message,
                    request, requestBody, requestHeaders, string.Empty, string.Empty, startedAt, stopwatch);
            }
        }

        private static ExternalApiResponseModel<T> CreateResponse<T>(
            T data, HttpStatusCode code, string message, HttpRequestMessage request, string requestBody,
            string requestHeaders, string responseHeaders, string responseBody, DateTime startedAt, Stopwatch stopwatch)
        {
            stopwatch.Stop();
            var result = new ExternalApiResponseModel<T>(data, code, message)
            {
                RequestUrl = request == null || request.RequestUri == null ? string.Empty : request.RequestUri.AbsoluteUri,
                RequestMethod = request == null ? string.Empty : request.Method.Method,
                RequestHeaders = requestHeaders,
                RequestBody = requestBody,
                ResponseHeaders = responseHeaders,
                ResponseBody = SanitizeResponseBody(responseBody, request == null ? null : request.RequestUri),
                StartedAt = startedAt,
                CompletedAt = DateTime.UtcNow,
                DurationMs = stopwatch.ElapsedMilliseconds
            };
            return result;
        }

        private static string SerializeHeaders(HttpRequestMessage request)
        {
            if (request == null)
                return string.Empty;
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in request.Headers)
                headers[header.Key] = IsSensitiveHeader(header.Key) ? "[REDACTED]" : string.Join(",", header.Value);
            if (request.Content != null)
            {
                foreach (var header in request.Content.Headers)
                    headers[header.Key] = IsSensitiveHeader(header.Key) ? "[REDACTED]" : string.Join(",", header.Value);
            }
            return JsonConvert.SerializeObject(headers);
        }

        private static string SerializeHeaders(HttpResponseMessage response)
        {
            if (response == null)
                return string.Empty;
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var header in response.Headers)
                headers[header.Key] = string.Join(",", header.Value);
            if (response.Content != null)
            {
                foreach (var header in response.Content.Headers)
                    headers[header.Key] = string.Join(",", header.Value);
            }
            return JsonConvert.SerializeObject(headers);
        }

        private static bool IsSensitiveHeader(string name)
        {
            return string.Equals(name, "Authorization", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Cookie", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Set-Cookie", StringComparison.OrdinalIgnoreCase);
        }

        private static string SanitizeResponseBody(string responseBody, Uri requestUri)
        {
            if (string.IsNullOrWhiteSpace(responseBody) || requestUri == null
                || requestUri.AbsolutePath.IndexOf("token", StringComparison.OrdinalIgnoreCase) < 0)
                return responseBody;
            try
            {
                var json = JObject.Parse(responseBody);
                if (json["access_token"] != null)
                    json["access_token"] = "[REDACTED]";
                if (json["refresh_token"] != null)
                    json["refresh_token"] = "[REDACTED]";
                return json.ToString(Formatting.None);
            }
            catch (JsonException)
            {
                return "[REDACTED TOKEN RESPONSE]";
            }
        }

        private static void ValidateLead(ShbFinanceLeadRequest lead)
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(lead.Source)) missing.Add("source");
            if (lead.TsLeadId <= 0) missing.Add("tsLeadId");
            if (string.IsNullOrWhiteSpace(lead.FullName)) missing.Add("fullName");
            if (string.IsNullOrWhiteSpace(lead.PhoneNumber)) missing.Add("phoneNumber");
            if (lead.LoanAmtPropose <= 0) missing.Add("loanAmtPropose");
            if (string.IsNullOrWhiteSpace(lead.SaleUser)) missing.Add("saleUser");
            if (string.IsNullOrWhiteSpace(lead.Address)) missing.Add("address");
            if (string.IsNullOrWhiteSpace(lead.Province)) missing.Add("province");
            if (string.IsNullOrWhiteSpace(lead.District)) missing.Add("district");
            if (string.IsNullOrWhiteSpace(lead.ProductCode)) missing.Add("productCode");
            if (missing.Count > 0)
                throw new ArgumentException("Lead thiếu trường bắt buộc của SHB Finance: " + string.Join(", ", missing), "lead");

            var invalid = new List<string>();
            if (!Regex.IsMatch(lead.PhoneNumber.Trim(), "^(84|\\+84|0)(3[2-9]|5[2689]|7[06789]|8\\d|9\\d)\\d{7}$"))
                invalid.Add("phoneNumber phải đúng định dạng số điện thoại Việt Nam");
            if (!Regex.IsMatch(lead.Province.Trim(), "^\\d{2}$"))
                invalid.Add("province phải gồm đúng 2 chữ số");
            if (!string.IsNullOrWhiteSpace(lead.NationalId)
                && !Regex.IsMatch(lead.NationalId.Trim(), "^(\\d{9}|\\d{12})$"))
                invalid.Add("nationalId phải gồm 9 hoặc 12 chữ số");
            if (!string.IsNullOrWhiteSpace(lead.ScoreRange))
            {
                var scoreMatch = Regex.Match(lead.ScoreRange.Trim(), "^(\\d+)-(\\d+)$");
                long minScore;
                long maxScore;
                if (!scoreMatch.Success
                    || !long.TryParse(scoreMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out minScore)
                    || !long.TryParse(scoreMatch.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out maxScore)
                    || minScore >= maxScore)
                    invalid.Add("scoreRange phải có dạng min-max và min < max");
            }
            if (invalid.Count > 0)
                throw new ArgumentException("Lead không hợp lệ: " + string.Join("; ", invalid), "lead");

            if (!string.IsNullOrWhiteSpace(lead.Sex)
                && !string.Equals(lead.Sex, "M", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(lead.Sex, "F", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(lead.Sex, "MALE", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(lead.Sex, "FEMALE", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(lead.Sex, "NAM", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(lead.Sex, "NU", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Sex must be M, MALE, NAM, F, FEMALE, or NU.", "lead");
        }

        private static JsonSerializerSettings CreateJsonSettings()
        {
            return new JsonSerializerSettings
            {
                ContractResolver = new CamelCasePropertyNamesContractResolver(),
                NullValueHandling = NullValueHandling.Ignore
            };
        }

        public void Dispose()
        {
            if (_ownsHttpClient)
                _httpClient.Dispose();
        }
    }

    public class ShbFinanceLeadRequest
    {
        public string FlowName { get; set; }
        public string Source { get; set; }
        public long TsLeadId { get; set; }
        public string FullName { get; set; }
        public string NationalId { get; set; }
        public string IssueDate { get; set; }
        public string IssuePlace { get; set; }
        public string Sex { get; set; }
        public string DateOfBirth { get; set; }
        public string PhoneNumber { get; set; }
        public decimal LoanAmtPropose { get; set; }
        public int? LoanTerm { get; set; }
        public string SaleMobile { get; set; }
        public string SaleUser { get; set; }
        public string SaleCode { get; set; }
        public string SaleName { get; set; }
        public string TeamLeadSale { get; set; }
        public string SaleNote { get; set; }
        public string Address { get; set; }
        public string Province { get; set; }
        public string District { get; set; }
        public string ScoreRange { get; set; }
        public string ProductCode { get; set; }
        public string TelcoCode { get; set; }
        public int? IncomeLevel { get; set; }
        public string Metadata { get; set; }
        public string Timestamp { get; set; }
    }

    public class ShbFinanceApiResponse<T>
    {
        [JsonProperty("status")]
        public string Status { get; set; }
        [JsonProperty("message")]
        public string Message { get; set; }
        [JsonProperty("timestamp")]
        public string Timestamp { get; set; }
        [JsonProperty("data")]
        public T Data { get; set; }
        [JsonProperty("error")]
        public ShbFinanceApiError Error { get; set; }
    }

    public class ShbFinanceApiError
    {
        [JsonProperty("errorCode")]
        public string ErrorCode { get; set; }
        [JsonProperty("errorMsg")]
        public string ErrorMessage { get; set; }
    }

    public class ShbFinanceTokenResponse
    {
        [JsonProperty("access_token")]
        public string AccessToken { get; set; }
        [JsonProperty("scope")]
        public string Scope { get; set; }
        [JsonProperty("token_type")]
        public string TokenType { get; set; }
        [JsonProperty("expires_in")]
        public string ExpiresIn { get; set; }
    }

    public class ShbFinanceLeadResult
    {
        [JsonProperty("leadStatus")]
        public string LeadStatus { get; set; }
        [JsonProperty("leadId")]
        public string LeadId { get; set; }
    }

    public class ShbFinanceLeadStatus
    {
        [JsonProperty("leadStatus")]
        public string LeadStatus { get; set; }
        [JsonProperty("leadId")]
        public string LeadId { get; set; }
        [JsonProperty("crmId")]
        public string CrmId { get; set; }
        [JsonProperty("appCode")]
        public string AppCode { get; set; }
    }
}
