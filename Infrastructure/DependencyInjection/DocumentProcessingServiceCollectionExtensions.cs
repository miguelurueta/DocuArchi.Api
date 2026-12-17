using DocuArchi.Api.Infrastructure.Swagger;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.DocumentProcessing.Ocr.Artifacts;
using MiApp.Services.Service.DocumentProcessing.Office.Artifacts;
using MiApp.Services.Service.DocumentProcessing.Office.Conversion;
using MiApp.Services.Service.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.DocumentProcessing.Office.Extraction;
using MiApp.Services.Service.DocumentProcessing.Office.Quality;
using MiApp.Services.Service.DocumentProcessing.Ocr.Workers;
using MiApp.Services.Service.DocumentProcessing.Office.Workers;
using DocuArchi.Api.Infrastructure.HostedServices;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace DocuArchi.Api.Infrastructure.DependencyInjection
{
    public static class DocumentProcessingServiceCollectionExtensions
    {
        /// <summary>Registra servicios, repositorios y workers existentes junto a administración y consulta storage.</summary>
        /// <param name="services">Contenedor de servicios de la API.</param>
        /// <param name="configuration">Configuración del servidor, sin activaciones automáticas del procesamiento.</param>
        /// <returns>El mismo contenedor con dependencias scoped y opciones del módulo.</returns>
        /// <remarks>AddDocumentProcessing conserva el nombre público de la extensión utilizada por Program y pruebas.</remarks>
        public static IServiceCollection AddDocumentProcessing(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.ConfigureSwaggerGen(opciones => opciones.OperationFilter<StorageProcessingPermissionsOperationFilter>());
            services.Configure<StorageProcessingOptions>(configuration.GetSection("DocumentProcessing:StorageIntegration"));
            services.Configure<StorageProcessingDispatchOptions>(configuration.GetSection("DocumentProcessing:StorageIntegration:Dispatch"));
            services.Configure<StorageProcessingQueryOptions>(configuration.GetSection("DocumentProcessing:StorageIntegration:Query"));
            services.TryAddScoped<DocuArchi.Api.Infrastructure.Observability.IRequestCorrelationContext,
                DocuArchi.Api.Infrastructure.Observability.RequestCorrelationContext>();
            services.AddScoped<IStorageProcessingAdministrativeReadRepository, StorageProcessingAdministrativeReadRepository>();
            services.AddScoped<IStorageProcessingAdministrativeOperationRepository, StorageProcessingAdministrativeOperationRepository>();
            services.AddScoped<IStorageProcessingReadAuthorizationRepository, StorageProcessingReadAuthorizationRepository>();
            services.AddScoped<IStorageProcessingTextQueryRepository, StorageProcessingTextQueryRepository>();
            services.AddScoped<IStorageProcessingTextVersionService, StorageProcessingTextVersionService>();
            services.AddScoped<IStorageProcessingTextQueryService, StorageProcessingTextQueryService>();
            services.AddScoped<IStorageProcessingAdministrationService, StorageProcessingAdministrationService>();
            services.AddScoped<StorageProcessingStore>();
            services.AddScoped<IStorageProcessingDispatchRepository, StorageProcessingDispatchRepository>();
            services.AddScoped<IStorageProcessingResultRepository, StorageProcessingResultRepository>();
            services.AddScoped<IStorageProcessingFileSourceResolver, StorageProcessingFileSourceResolver>();
            services.AddScoped<IStorageProcessingJobFactory, StorageProcessingJobFactory>();
            services.AddScoped<IStorageProcessingResultService, StorageProcessingResultService>();
            services.AddScoped<IStorageProcessingDispatcher, StorageProcessingDispatcher>();
            services.AddScoped<IStorageProcessingBackfillRepository, StorageProcessingBackfillRepository>();
            services.AddScoped<IStorageProcessingBackfillPreparation, StorageProcessingBackfillPreparation>();
            services.AddScoped<IStorageProcessingBackfillService, StorageProcessingBackfillService>();
            services.AddHttpContextAccessor();
            services.TryAddScoped<MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim.ICurrentUserService,
                MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim.CurrentUserService>();
            services.TryAddScoped<IOcrJobRepository, OcrJobRepository>();
            services.TryAddScoped<MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming.IStorageNamingService,
                MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming.StorageNamingService>();
            services.AddScoped<IStorageProcessingIdentityResolver, StorageProcessingIdentityResolver>();
            services.AddScoped<IStorageProcessingAdmissionService, StorageProcessingAdmissionService>();
            services.TryAddScoped<IOcrConfigurationRepository, OcrConfigurationRepository>();
            services.AddScoped<IStorageProcessingPolicyResolver, StorageProcessingPolicyResolver>();
            services.AddScoped<IStorageProcessingPolicyRepository, StorageProcessingPolicyRepository>();
            services.AddScoped<IStorageProcessingIntentRepository, StorageProcessingIntentRepository>();
            services.AddScoped<IStorageProcessingManifestRepository, StorageProcessingManifestRepository>();
            services.AddScoped<IStorageProcessingExtractionLinkRepository, StorageProcessingExtractionLinkRepository>();
            var workerSection = configuration.GetSection("DocumentProcessing:OcrWorker");
            services.Configure<DocumentProcessingOcrWorkerOptions>(workerSection);
            services.Configure<DocumentProcessingOfficeWorkerOptions>(
                configuration.GetSection("DocumentProcessing:OfficeWorker"));
            services.Configure<RespuestaHistoricalOcrOptions>(
                configuration.GetSection("RespuestaHistoricalContext:DocumentExtraction:Ocr"));
            services.Configure<RespuestaHistoricalOfficeExtractionOptions>(
                configuration.GetSection("RespuestaHistoricalContext:DocumentExtraction:Office"));

            services.AddScoped<IDocumentProcessingRepository, DocumentProcessingRepository>();
            services.AddScoped<IOfficeConfigurationRepository, OfficeConfigurationRepository>();
            services.AddScoped<IOfficeJobRepository, OfficeJobRepository>();
            services.AddScoped<IOfficeArtifactRepository, OfficeArtifactRepository>();
            services.AddScoped<IOfficeTextChunkRepository, OfficeTextChunkRepository>();
            services.AddScoped<IOfficeConfigurationResolver, OfficeConfigurationResolver>();
            services.AddScoped<IRespuestaHistoricalLegacyDocConverter, RespuestaHistoricalLibreOfficeDocConverter>();
            services.AddScoped<IOfficeLegacyConverter, OfficeLegacyConverter>();
            services.AddScoped<IOfficeTextExtractor, OfficeTextExtractor>();
            services.AddScoped<IOfficeTextQualityEvaluator, OfficeTextQualityEvaluator>();
            services.AddScoped<IOfficeArtifactStore, OfficeArtifactStore>();
            services.AddScoped<IOfficeTextChunkService, OfficeTextChunkService>();
            services.AddScoped<IOfficeDocumentConverter, LibreOfficeDocumentConverter>();
            services.AddScoped<IOfficePdfaValidator, ExternalProcessOfficePdfaValidator>();
            services.AddScoped<IOfficeDocumentConversionService, OfficeDocumentConversionService>();
            services.AddScoped<IOfficeRetentionPolicyResolver, OfficeRetentionPolicyResolver>();
            services.AddScoped<IOfficeExtractionService, OfficeExtractionService>();
            services.AddScoped<IOcrArtifactRepository, OcrArtifactRepository>();
            services.AddScoped<IOcrTextChunkRepository, OcrTextChunkRepository>();
            services.AddScoped<IDocumentProcessingService, DocumentProcessingService>();
            services.AddScoped<IDocumentProcessingSourceResolver, TemporaryUploadDocumentProcessingSourceResolver>();
            services.AddScoped<IDocumentProcessingSourceResolver, StoredDocumentProcessingSourceResolver>();
            services.AddScoped<IDocumentProcessingSourceResolver, PhysicalPathDocumentProcessingSourceResolver>();
            services.AddScoped<IReemplazoPdfDocumentLocationRepository, ReemplazoPdfDocumentLocationRepository>();
            services.AddScoped<IStorageRouteRepository, StorageRouteRepository>();
            services.AddScoped<IStorageFolderLegacyPolicy, StorageFolderLegacyPolicy>();
            services.AddScoped<IStoragePathResolver, StoragePathResolver>();
            services.AddScoped<IDocumentProcessingStoredDocumentResolver, StoredDocumentDocumentProcessingResolver>();
            services.AddScoped<IDocumentProcessingOcrTextReadService, DocumentProcessingOcrTextReadService>();
            services.AddScoped<IOcrDocumentProcessorAdapter, OcrDocumentProcessorAdapter>();
            services.AddScoped<IOfficeDocumentProcessorAdapter, OfficeDocumentProcessorAdapter>();
            services.AddScoped<IOcrArtifactReflectionService, OcrArtifactReflectionService>();
            services.AddScoped<IOfficeArtifactReflectionService, OfficeArtifactReflectionService>();
            services.AddScoped<IDocumentProcessingOcrWorkerCoordinator, DocumentProcessingOcrWorkerCoordinator>();
            services.AddScoped<IDocumentProcessingOfficeWorkerCoordinator, DocumentProcessingOfficeWorkerCoordinator>();
            services.AddScoped<IOcrJobProcessor, DocumentProcessingOcrJobProcessor>();
            services.AddScoped<IOfficeJobQueueService, OfficeJobQueueService>();
            services.AddScoped<IOfficeJobWorker, OfficeJobWorker>();
            services.AddScoped<IOfficeJobProcessor, OfficeJobProcessor>();
            services.AddScoped<IOfficeOperationalReportService, OfficeOperationalReportService>();
            services.AddHostedService<OcrWorkerHostedService>();
            services.AddHostedService<OfficeWorkerHostedService>();

            return services;
        }
    }
}
