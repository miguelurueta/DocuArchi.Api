using MiApp.Services.Service.DocumentProcessing.Core;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace DocuArchi.Api.Infrastructure.HostedServices
{
    public sealed class OcrWorkerHostedService : BackgroundService
    {
        private readonly Dictionary<string, long> _recoveryCursors = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _dispatchCursors = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _backfillCursors = new(StringComparer.OrdinalIgnoreCase);
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<OcrWorkerHostedService> _logger;
        private readonly DocumentProcessingOcrWorkerOptions _options;
        private readonly StorageProcessingOptions _integration;
        private readonly StorageProcessingDispatchOptions _dispatch;

        public OcrWorkerHostedService(
            IServiceScopeFactory scopeFactory,
            IOptions<DocumentProcessingOcrWorkerOptions>? options,
            ILogger<OcrWorkerHostedService> logger,
            IOptions<StorageProcessingOptions>? integration = null,
            IOptions<StorageProcessingDispatchOptions>? dispatch = null)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _options = options?.Value ?? new DocumentProcessingOcrWorkerOptions();
            _integration = integration?.Value ?? new();
            _dispatch = dispatch?.Value ?? new();
        }

        /// <summary>Ejecuta el ciclo del worker existente cuando está habilitado y conserva el seguimiento durante reinicios.</summary>
        /// <param name="stoppingToken">Cancelación de cierre del host.</param>
        /// <returns>Tarea del worker hasta su deshabilitación o cancelación.</returns>
        /// <remarks>ExecuteAsync conserva el nombre impuesto por BackgroundService; excepción LEG-07.</remarks>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled)
            {
                _logger.LogInformation("docproc_ocr_worker_hosted_disabled");
                return;
            }

            _logger.LogInformation(
                "docproc_ocr_worker_hosted_started defaultDbAlias={DefaultDbAlias} pollIntervalSeconds={PollIntervalSeconds} maxBatchSize={MaxBatchSize}",
                _options.DefaultDbAlias,
                _options.PollIntervalSeconds,
                _options.MaxBatchSize);

            try
            {
                using var timer = new PeriodicTimer(GetInterval());
                await EjecutarLoteAsync(stoppingToken);
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    await EjecutarLoteAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogDebug("docproc_ocr_worker_hosted_stopped");
            }
            catch (Exception ex)
            {
                SafeLogError(ex, "docproc_ocr_worker_hosted_failed errorCode={ErrorCode}", "DOCPROC_OCR_WORKER_HOSTED_FAILED");
            }
        }

        /// <summary>Recorre los aliases permitidos sin compartir servicios scoped entre bases ni iteraciones.</summary>
        /// <param name="stoppingToken">Cancelación del ciclo de fondo.</param>
        /// <returns>Tarea completada tras intentar un lote por alias configurado.</returns>
        private async Task EjecutarLoteAsync(CancellationToken stoppingToken)
        {
            foreach (var alias in StorageProcessingWorkerAliases.Resolve(_scopeFactory, _options.DefaultDbAlias, _integration, _dispatch)) {
                stoppingToken.ThrowIfCancellationRequested();
                await EjecutarAliasAsync(alias, stoppingToken);
            }
        }

        /// <summary>Recupera admisiones, despacha procesamiento y reconcilia contextos admitidos en un scope nuevo antes de consumir trabajos.</summary>
        /// <param name="alias">Alias permitido del ciclo de fondo.</param>
        /// <param name="stoppingToken">Cancelación del host.</param>
        /// <returns>Tarea completada tras el lote acotado; fallos seguros quedan disponibles para reintento posterior.</returns>
        private async Task EjecutarAliasAsync(string alias, CancellationToken stoppingToken)
        {
            try {
                using var recoveryScope = _scopeFactory.CreateScope();
                var recovery = recoveryScope.ServiceProvider.GetService<MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService>();
                if (recovery is not null) {
                    var page = await recovery.ReconcileAsync(alias, _recoveryCursors.GetValueOrDefault(alias), stoppingToken);
                    _recoveryCursors[alias] = page.NextCursor;
                }
                var dispatcher = recoveryScope.ServiceProvider.GetService<IStorageProcessingDispatcher>();
                if (dispatcher is not null) _dispatchCursors[alias] = await dispatcher.RunPageAsync(alias, _dispatchCursors.GetValueOrDefault(alias), stoppingToken);
                var solicitudes = recoveryScope.ServiceProvider.GetService<MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext.Indexing.IReconciliacionIndexacionSolicitudService>();
                if (solicitudes is not null) await solicitudes.ReconciliarPendientesAsync(alias, stoppingToken);
                var backfill = recoveryScope.ServiceProvider.GetService<IStorageProcessingBackfillService>();
                if (backfill is not null) _backfillCursors[alias] = await backfill.RunPageAsync(alias, _backfillCursors.GetValueOrDefault(alias), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch { _logger.LogWarning("StorageProcessing reconciliation remains pending errorCode={ErrorCode}", "STORAGE_PROCESSING_RECOVERY_PENDING"); }
            var maxBatch = Math.Max(1, _options.MaxBatchSize);
            for (var index = 0; index < maxBatch && !stoppingToken.IsCancellationRequested; index++)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var coordinator = scope.ServiceProvider.GetRequiredService<IDocumentProcessingOcrWorkerCoordinator>();
                    var result = await coordinator.ExecuteNextAsync(
                        alias,
                        string.IsNullOrWhiteSpace(_options.WorkerUser) ? "ocr-worker" : _options.WorkerUser.Trim(),
                        stoppingToken);

                    if (result.FinalStatus == "no_job")
                    {
                        return;
                    }

                    _logger.LogInformation(
                        "docproc_ocr_worker_hosted_iteration docprocJobId={DocprocJobId} ocrJobId={OcrJobId} finalStatus={FinalStatus} success={Success} errorCode={ErrorCode}",
                        result.DocprocJobId,
                        result.OcrJobId,
                        result.FinalStatus,
                        result.Success,
                        result.ErrorCode);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    SafeLogError(ex, "docproc_ocr_worker_hosted_iteration_failed errorCode={ErrorCode}", "DOCPROC_OCR_WORKER_HOSTED_FAILED");
                }
            }
        }

        private TimeSpan GetInterval()
        {
            return TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds));
        }

        private void SafeLogError(Exception exception, string message, params object[] args)
        {
            try
            {
                _logger.LogError(message, args);
            }
            catch
            {
                // Logging providers must not terminate the OCR background worker.
            }
        }
    }

    public sealed class DocumentProcessingOcrWorkerOptions
    {
        public bool Enabled { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string WorkerUser { get; set; } = "ocr-worker";
        public int PollIntervalSeconds { get; set; } = 10;
        public int MaxBatchSize { get; set; } = 1;
    }
}
