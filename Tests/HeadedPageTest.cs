using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Allure.Commons;
using AllureLabel = Allure.Commons.Label;
using AllureStepResult = Allure.Commons.StepResult;
using AllureStatus = Allure.Commons.Status;
using AllureStatusDetails = Allure.Commons.StatusDetails;
using AllureTestResult = Allure.Commons.TestResult;
using AllureTestResultContainer = Allure.Commons.TestResultContainer;
using Microsoft.Playwright.MSTest;

namespace PlaywrightTests.Tests;

/// <summary>
/// Base test that forces Playwright to launch headed so the browser UI is visible during debugging.
/// </summary>
public class HeadedPageTest : PageTest
{
    private static readonly Lazy<AllureLifecycle> AllureLazy = new(() => AllureLifecycle.Instance);
    private AllureLifecycle Allure => AllureLazy.Value;
    private static readonly string AllureResultsRoot;

    private string _allureContainerId = string.Empty;
    private string _allureTestId = string.Empty;
    private long _testStart;
    private bool _tracingStarted;
    private bool _allureStarted;
    private bool _allureHealthy = true;

    [TestInitialize]
    public async Task TestInitialize()
    {
        _allureContainerId = Guid.NewGuid().ToString();
        _allureTestId = Guid.NewGuid().ToString();
        _testStart = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var container = new AllureTestResultContainer
        {
            uuid = _allureContainerId,
            name = TestContext.FullyQualifiedTestClassName,
            start = _testStart,
            children = new List<string>()
        };

        var testResult = new AllureTestResult
        {
            uuid = _allureTestId,
            name = TestContext.TestName,
            fullName = $"{TestContext.FullyQualifiedTestClassName}.{TestContext.TestName}",
            start = _testStart,
            labels = new List<AllureLabel>
            {
                new() { name = "suite", value = TestContext.FullyQualifiedTestClassName },
                new() { name = "testClass", value = TestContext.FullyQualifiedTestClassName },
                new() { name = "package", value = TestContext.FullyQualifiedTestClassName },
                new() { name = "framework", value = "mstest" },
                new() { name = "host", value = Environment.MachineName }
            }
        };

        try
        {
            Allure.StartTestContainer(container);
            Allure.StartTestCase(_allureContainerId, testResult);
            Allure.UpdateTestContainer(_allureContainerId, c => c.children.Add(_allureTestId));
            _allureStarted = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[allure] failed to start test container/case: {ex.Message}");
        }

        await Context.Tracing.StartAsync(new()
        {
            Title = $"{TestContext.FullyQualifiedTestClassName}.{TestContext.TestName}",
            Screenshots = true,
            Snapshots = true,
            Sources = true
        });
        _tracingStarted = true;
    }

    [TestCleanup]
    public async Task TestCleanup()
    {
        var resultsRoot = string.IsNullOrWhiteSpace(TestContext.TestRunResultsDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "TestResults")
            : TestContext.TestRunResultsDirectory;

        var traceDir = Path.Combine(resultsRoot, "traces");
        Directory.CreateDirectory(traceDir);

        var tracePath = Path.Combine(traceDir,
            $"{TestContext.FullyQualifiedTestClassName}.{TestContext.TestName}.zip");

        Console.WriteLine($"[trace] saving trace to {tracePath}");

        if (_tracingStarted)
        {
            await Context.Tracing.StopAsync(new() { Path = tracePath });
            TestContext.AddResultFile(tracePath);
        }

        if (_allureStarted && _allureHealthy)
        {
            var status = MapOutcomeToAllure(TestContext.CurrentTestOutcome);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            Allure.UpdateTestCase(_allureTestId, result =>
            {
                result.status = status;
                result.stop = now;
                result.statusDetails = status == AllureStatus.failed || status == AllureStatus.broken
                    ? new AllureStatusDetails { message = TestContext.CurrentTestOutcome.ToString() }
                    : null;
            });

            Allure.StopTestCase(_allureTestId);
            Allure.WriteTestCase(_allureTestId);

            Allure.UpdateTestContainer(_allureContainerId, c => c.stop = now);
            Allure.StopTestContainer(_allureContainerId);
            Allure.WriteTestContainer(_allureContainerId);
        }
    }
    
    static HeadedPageTest()
    {
        // Ensure Allure writes to a stable project-level directory.
        AllureResultsRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "allure-results"));
        Directory.CreateDirectory(AllureResultsRoot);

        var runtimeAllureConfig = Path.Combine(AppContext.BaseDirectory, "allureConfig.runtime.json");
        var allureConfigJson = JsonSerializer.Serialize(new
        {
            directory = AllureResultsRoot,
            links = new[] { "issue:{}/browse/{}", "tms:{}/tests/{}" }
        });
        File.WriteAllText(runtimeAllureConfig, allureConfigJson);
        Environment.SetEnvironmentVariable("ALLURE_RESULTS_DIR", AllureResultsRoot);
        Environment.SetEnvironmentVariable("ALLURE_CONFIG", runtimeAllureConfig);

        // Ensure headed/debug-friendly defaults even if runsettings are not picked up by the runner.
        Environment.SetEnvironmentVariable("HEADED", "1");
        Environment.SetEnvironmentVariable("BROWSER", "chromium");
    }

    protected void AddAllureLabel(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(_allureTestId) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        Allure.UpdateTestCase(_allureTestId, result =>
        {
            result.labels ??= new List<AllureLabel>();
            result.labels.Add(new AllureLabel { name = name, value = value });
        });
    }

    protected async Task AllureStepAsync(string name, Func<Task> action)
    {
        if (!_allureStarted)
        {
            await action();
            return;
        }

        var start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var stepId = Guid.NewGuid().ToString();
        var stepStarted = false;

        try
        {
            Allure.StartStep(_allureTestId, stepId, new AllureStepResult
            {
                name = name,
                start = start
            });
            stepStarted = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[allure] failed to start step: {ex.Message}");
        }

        try
        {
            await action();
            var stop = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (stepStarted)
            {
                try
                {
                    Allure.UpdateStep(stepId, s =>
                    {
                        s.status = AllureStatus.passed;
                        s.stop = stop;
                    });
                    Allure.StopStep(stepId);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[allure] failed to update/stop step: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            var stop = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (stepStarted)
            {
                try
                {
                    Allure.UpdateStep(stepId, s =>
                    {
                        s.status = AllureStatus.failed;
                        s.stop = stop;
                        s.statusDetails = new AllureStatusDetails
                        {
                            message = ex.Message,
                            trace = ex.ToString()
                        };
                    });
                    Allure.StopStep(stepId);
                }
                catch (Exception updateEx)
                {
                    Console.WriteLine($"[allure] failed to update/stop failed step: {updateEx.Message}");
                }
            }
            throw;
        }
    }

    protected async Task<T> AllureStepAsync<T>(string name, Func<Task<T>> action)
    {
        if (!_allureStarted)
        {
            return await action();
        }

        var start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var stepId = Guid.NewGuid().ToString();
        var stepStarted = false;

        try
        {
            Allure.StartStep(_allureTestId, stepId, new AllureStepResult
            {
                name = name,
                start = start
            });
            stepStarted = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[allure] failed to start step: {ex.Message}");
        }

        try
        {
            var result = await action();
            var stop = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (stepStarted)
            {
                try
                {
                    Allure.UpdateStep(stepId, s =>
                    {
                        s.status = AllureStatus.passed;
                        s.stop = stop;
                    });
                    Allure.StopStep(stepId);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[allure] failed to update/stop step: {ex.Message}");
                }
            }
            return result;
        }
        catch (Exception ex)
        {
            var stop = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (stepStarted)
            {
                try
                {
                    Allure.UpdateStep(stepId, s =>
                    {
                        s.status = AllureStatus.failed;
                        s.stop = stop;
                        s.statusDetails = new AllureStatusDetails
                        {
                            message = ex.Message,
                            trace = ex.ToString()
                        };
                    });
                    Allure.StopStep(stepId);
                }
                catch (Exception updateEx)
                {
                    Console.WriteLine($"[allure] failed to update/stop failed step: {updateEx.Message}");
                }
            }
            throw;
        }
    }

    private static AllureStatus MapOutcomeToAllure(UnitTestOutcome outcome) =>
        outcome switch
        {
            UnitTestOutcome.Passed => AllureStatus.passed,
            UnitTestOutcome.Failed => AllureStatus.failed,
            UnitTestOutcome.Error => AllureStatus.broken,
            UnitTestOutcome.Aborted => AllureStatus.broken,
            UnitTestOutcome.Timeout => AllureStatus.failed,
            UnitTestOutcome.Inconclusive => AllureStatus.none,
            UnitTestOutcome.NotRunnable => AllureStatus.broken,
            UnitTestOutcome.Unknown => AllureStatus.none,
            _ => AllureStatus.none
        };

}
