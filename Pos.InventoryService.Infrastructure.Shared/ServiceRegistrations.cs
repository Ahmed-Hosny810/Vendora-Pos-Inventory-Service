using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pos.InventoryService.Application.Common.Options;
using Pos.InventoryService.Application.Interfaces.Publisher;
using Pos.InventoryService.Application.Interfaces.Services;
using Pos.InventoryService.Infrastructure.Shared.Options;
using Pos.InventoryService.Infrastructure.Shared.Publisher;
using Pos.InventoryService.Infrastructure.Shared.Services;
using Pos.InventoryService.Infrastructure.Shared.Workers;

namespace Pos.InventoryService.Infrastructure.Shared
{
    public static class ServiceRegistration
    {
        public static IServiceCollection AddSharedInfrastructureServices(this IServiceCollection services,IConfiguration configuration)
        {

            services.AddScoped<IStockReservationReleaseService,StockReservationReleaseService>();

            services.Configure<StockReservationExpirationOptions>(configuration.GetSection(nameof(StockReservationExpirationOptions)));

            services.AddHostedService<StockReservationExpirationWorker>();

            services.AddHostedService<OutboxPublisherWorker>();

            services.AddSingleton<IEventPublisher, RabbitMqEventPublisher>();

            services.AddOptions<OutboxPublisherOptions>()
                .Bind(configuration.GetSection(nameof(OutboxPublisherOptions)))
                .Validate(x => x.PollingIntervalSeconds > 0 && x.BatchSize > 0 &&
                    x.PublishTimeoutSeconds > 0 && x.MaxAttempts > 0 &&
                    x.InitialRetryDelaySeconds > 0 && x.MaxRetryDelaySeconds >= x.InitialRetryDelaySeconds,
                    "Outbox intervals, batch size and retry limits must be positive and consistent.")
                .ValidateOnStart();

            services.AddOptions<RabbitMqOptions>()
                .Bind(configuration.GetSection(nameof(RabbitMqOptions)))
                .Validate(x => !configuration.GetValue<bool>("OutboxPublisherOptions:Enabled") ||
                    (!string.IsNullOrWhiteSpace(x.HostName) && x.Port is > 0 and <= 65535 &&
                     !string.IsNullOrWhiteSpace(x.UserName) && !string.IsNullOrWhiteSpace(x.Password) &&
                     !string.IsNullOrWhiteSpace(x.VirtualHost) && !string.IsNullOrWhiteSpace(x.ExchangeName)),
                    "Configure RabbitMqOptions before enabling the outbox publisher.")
                .ValidateOnStart();

            services.AddScoped<OutboxDispatcher>();

            services.AddOptions<RabbitMqConsumerOptions>()
                .Bind(configuration.GetSection(nameof(RabbitMqConsumerOptions)))
                .Validate(options => !string.IsNullOrWhiteSpace(options.SourceExchangeName) &&
                    !string.IsNullOrWhiteSpace(options.QueueName) &&
                    !string.IsNullOrWhiteSpace(options.DeadLetterExchange) &&
                    !string.IsNullOrWhiteSpace(options.DeadLetterQueue),
                    "Consumer exchange and queue names are required.")
                .Validate(options => options.RoutingKeys != null &&
                    options.RoutingKeys.Length > 0 &&
                    options.RoutingKeys.All(key => !string.IsNullOrWhiteSpace(key)),
                    "At least one consumer routing key is required.")
                .Validate(options => options.PrefetchCount > 0 && options.MaxDeliveryAttempts > 0,
                    "Consumer prefetch count and delivery attempts must be positive.")
                .ValidateOnStart();

            services.AddScoped<IInboxEventDispatcher, InboxEventDispatcher>();
            services.AddHostedService<RabbitMqConsumerWorker>();

            return services;
        }
    }
}
