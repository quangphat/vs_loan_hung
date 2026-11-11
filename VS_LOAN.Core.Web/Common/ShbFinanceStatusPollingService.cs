using HttpClientService;
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using VS_LOAN.Core.Entity;
using VS_LOAN.Core.Entity.Model;
using VS_LOAN.Core.Repository;

namespace VS_LOAN.Core.Web
{
    /// <summary>
    /// Polls partner status while the IIS application is alive. The timer is deliberately
    /// guarded so a slow partner response cannot start an overlapping polling run.
    /// </summary>
    public sealed class ShbFinanceStatusPollingService : IDisposable
    {
        private readonly ShbFinanceRepository _repository;
        private Timer _timer;
        private int _running;
        private bool _disposed;

        public ShbFinanceStatusPollingService()
        {
            _repository = new ShbFinanceRepository();
        }

        public void Start()
        {
            if (_disposed)
                return;
            _timer = new Timer(TimerCallback, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        }

        public async Task RunOnceAsync()
        {
            if (_disposed || Interlocked.Exchange(ref _running, 1) == 1)
                return;
            try
            {
                var settings = await GetActiveSettingsAsync();
                if (settings == null)
                    return;

                var leads = await _repository.GetLeadsPendingTrackAsync();
                if (leads == null || leads.Count == 0)
                    return;

                using (var client = new ShbFinanceClient(settings.BaseUrl))
                {
                    var tokenResponse = await client.GetAccessTokenAsync(settings.ConsumerKey, settings.ConsumerSecret, 3600);
                    await LogApiCallAsync(null, settings.EnvironmentCode, "TOKEN", tokenResponse);
                    if (!HasToken(tokenResponse))
                        return;

                    var accessToken = tokenResponse.Data.AccessToken;
                    foreach (var lead in leads)
                    {
                        try
                        {
                            var response = await client.TrackLeadAsync(lead.PartnerLeadId, accessToken);
                            await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "TRACK_STATUS", response);
                            if (response != null && response.Code == HttpStatusCode.Unauthorized)
                            {
                                tokenResponse = await client.GetAccessTokenAsync(settings.ConsumerKey, settings.ConsumerSecret, 3600);
                                await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "TOKEN", tokenResponse);
                                if (!HasToken(tokenResponse))
                                    continue;
                                accessToken = tokenResponse.Data.AccessToken;
                                response = await client.TrackLeadAsync(lead.PartnerLeadId, accessToken);
                                await LogApiCallAsync(lead.Id, settings.EnvironmentCode, "TRACK_STATUS", response);
                            }

                            var data = response == null || response.Data == null ? null : response.Data.Data;
                            if (data == null || string.IsNullOrWhiteSpace(data.LeadStatus))
                                continue;

                            await _repository.UpdateLeadAfterTrackAsync(lead.Id, data.LeadStatus, data.LeadStatus,
                                data.CrmId, data.AppCode, response.Data.Message, 0);
                            if (!string.Equals(lead.Status, data.LeadStatus, StringComparison.OrdinalIgnoreCase))
                            {
                                await _repository.CreateNotificationAsync(new ShbFinanceNotificationRecord
                                {
                                    LeadId = lead.Id,
                                    Type = "LEAD_STATUS",
                                    Title = "Trạng thái lead tự động cập nhật",
                                    Message = string.Format("{0}: {1}{2}", lead.LeadCode, data.LeadStatus,
                                        string.IsNullOrWhiteSpace(response.Data.Message) ? string.Empty : " - " + response.Data.Message),
                                    CreatedBy = 0,
                                    TargetUserId = lead.OwnerUserId
                                });
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Trace.TraceError("SHB Finance status polling failed for lead {0}: {1}", lead.Id, ex);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("SHB Finance status polling failed: " + ex);
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
            }
        }

        private async void TimerCallback(object state)
        {
            await RunOnceAsync().ConfigureAwait(false);
        }

        private async Task<ShbFinanceEnvironmentSettings> GetActiveSettingsAsync()
        {
            var settings = await _repository.GetSettingsAsync(true);
            var active = settings == null ? null : settings.Find(x => x.IsActive);
            if (active == null || string.IsNullOrWhiteSpace(active.BaseUrl)
                || string.IsNullOrWhiteSpace(active.ConsumerKey) || string.IsNullOrWhiteSpace(active.ConsumerSecret))
                return null;
            return active;
        }

        private static bool HasToken(ExternalApiResponseModel<ShbFinanceTokenResponse> response)
        {
            return response != null && response.Data != null && !string.IsNullOrWhiteSpace(response.Data.AccessToken);
        }

        private async Task LogApiCallAsync<T>(int? leadId, string environmentCode, string operation,
            ExternalApiResponseModel<T> response)
        {
            if (response == null)
                return;
            var statusCode = (int)response.Code;
            await _repository.InsertApiLogAsync(new ShbFinanceApiLogRecord
            {
                LeadId = leadId,
                EnvironmentCode = environmentCode,
                Operation = operation,
                HttpMethod = response.RequestMethod,
                RequestUrl = response.RequestUrl,
                RequestHeaders = response.RequestHeaders,
                RequestBody = response.RequestBody,
                ResponseStatusCode = statusCode,
                ResponseHeaders = response.ResponseHeaders,
                ResponseBody = response.ResponseBody,
                IsSuccess = statusCode >= 200 && statusCode < 300 && string.IsNullOrWhiteSpace(response.ExceptionMessage),
                ErrorMessage = response.ExceptionMessage,
                StartedAt = response.StartedAt == default(DateTime) ? DateTime.UtcNow : response.StartedAt,
                CompletedAt = response.CompletedAt == default(DateTime) ? DateTime.UtcNow : response.CompletedAt,
                DurationMs = response.DurationMs,
                CreatedBy = 0,
                CreatedByName = "Tác vụ tự động"
            });
        }

        public void Dispose()
        {
            _disposed = true;
            if (_timer != null)
            {
                _timer.Dispose();
                _timer = null;
            }
        }
    }
}
