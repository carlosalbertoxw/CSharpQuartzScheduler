using CSharpQuartzScheduler.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Quartz;
using Quartz.Extensibility;

namespace CSharpQuartzScheduler.Tests;

/// <summary>
/// Ejecuta una rutina a través del scheduler real (fábrica de jobs de Quartz con DI, scope por
/// ejecución y <see cref="Jobs.RoutineJob"/>), no solo su registro.
/// </summary>
public class RoutineExecutionTests
{
    private static readonly JobKey TestJob = new("Test", "Tests");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Host con una sola rutina que nunca se dispara sola (cron en 2099): las pruebas la disparan
    /// a mano. El servicio <see cref="ExampleRoutineService.Key"/> se reemplaza por el de la prueba.
    /// </summary>
    private static IHost BuildHost(IRoutineService service)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Routines:0:Name"] = TestJob.Name,
            ["Routines:0:Group"] = TestJob.Group,
            ["Routines:0:Service"] = ExampleRoutineService.Key,
            ["Routines:0:CronExpression"] = "0 0 0 1 1 ? 2099",
        });
        builder.Services.AddLogging();
        builder.Services.AddRoutines(builder.Configuration);
        builder.Services.AddKeyedSingleton(ExampleRoutineService.Key, service);
        return builder.Build();
    }

    [Fact]
    public async Task TriggeredRoutine_RunsItsService()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = new BlockingRoutineService(block: false);
        using var host = BuildHost(service);
        var listener = new ResultListener();

        var scheduler = await host.Services.GetRequiredService<ISchedulerFactory>().GetScheduler(cancellationToken);
        scheduler.ListenerManager.AddJobListener(listener, [Matchers.Key(TestJob)]);
        try
        {
            await scheduler.Start(cancellationToken);
            await scheduler.TriggerJob(TestJob, cancellationToken);

            await service.Started.Task.WaitAsync(Timeout, cancellationToken);
            Assert.Null(await listener.Executed.Task.WaitAsync(Timeout, cancellationToken));
        }
        finally
        {
            await scheduler.Shutdown(waitForJobsToComplete: true, cancellationToken);
        }
    }

    [Fact]
    public async Task Interrupt_CancelsRunningRoutineWithoutFailure()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = new BlockingRoutineService(block: true);
        using var host = BuildHost(service);
        var listener = new ResultListener();

        var scheduler = await host.Services.GetRequiredService<ISchedulerFactory>().GetScheduler(cancellationToken);
        scheduler.ListenerManager.AddJobListener(listener, [Matchers.Key(TestJob)]);
        try
        {
            await scheduler.Start(cancellationToken);
            await scheduler.TriggerJob(TestJob, cancellationToken);
            await service.Started.Task.WaitAsync(Timeout, cancellationToken);

            Assert.True(await scheduler.Interrupt(TestJob, cancellationToken));

            await service.Cancelled.Task.WaitAsync(Timeout, cancellationToken);
            Assert.Null(await listener.Executed.Task.WaitAsync(Timeout, cancellationToken));
        }
        finally
        {
            await scheduler.Shutdown(waitForJobsToComplete: true, cancellationToken);
        }
    }

    /// <summary>Avisa cuando arranca y, si <paramref name="block"/>, espera hasta que lo cancelen.</summary>
    private sealed class BlockingRoutineService(bool block) : IRoutineService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            if (!block)
            {
                return;
            }

            try
            {
                await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled.TrySetResult();
                throw;
            }
        }
    }

    /// <summary>Entrega la excepción con la que terminó el job (<c>null</c> si terminó bien).</summary>
    private sealed class ResultListener : IJobListener
    {
        public TaskCompletionSource<JobExecutionException?> Executed { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Name => nameof(ResultListener);

        public ValueTask JobToBeExecuted(IJobExecutionContext context, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public ValueTask JobExecutionVetoed(IJobExecutionContext context, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public ValueTask JobWasExecuted(
            IJobExecutionContext context,
            JobExecutionException? jobException,
            CancellationToken cancellationToken = default)
        {
            Executed.TrySetResult(jobException);
            return ValueTask.CompletedTask;
        }

        public ValueTask JobProgressChanged(
            IJobExecutionContext context,
            FireInstanceProgress progress,
            CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }
}
