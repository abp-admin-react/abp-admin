using System;
using System.Collections.Generic;
using System.Threading;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.OperationLogs;

public class OperationLogActionFilterTests
{
    private const string TestCorrelationId = "filter-test-correlation-id";

    private sealed class StubController
    {
        [OperationLog("测试", "创建", BizNo = "{{id}}", Success = "创建了 {{name}}（{{_ret.value}}）")]
        public StubResult Create(Guid id, string name) => new() { Value = "rv" };

        [OperationLog("测试", "删除", BizNo = "{{id}}", Success = "删除了 {{id}}", Fail = "删除 {{id}} 失败：{{_error}}")]
        public void Delete(Guid id) => throw new InvalidOperationException("业务炸了");

        [OperationLog("测试", "返回错误码", Success = "ok")]
        public IActionResult Conflict() => new ConflictResult();

        [OperationLog("测试", "锁定", BizNo = "{{id}}", Success = "锁定了用户 {{user(id)}}")]
        public void Lock(Guid id) { }

        public void NoAttribute() { }
    }

    [OperationLog("测试", "类级兜底", Success = "类级注解生效")]
    private sealed class ClassLevelController
    {
        public void Ping() { }
    }

    private sealed class StubResult
    {
        public string Value { get; set; } = "";
    }

    private sealed class RecordingWriter : IOperationLogWriter
    {
        public List<OperationLogEntry> Entries { get; } = new();

        public Task WriteAsync(OperationLogEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCorrelationIdProvider : Volo.Abp.Tracing.ICorrelationIdProvider
    {
        public string? Get() => TestCorrelationId;

        public IDisposable Change(string? correlationId) => new NoopDisposable();

        private sealed class NoopDisposable : IDisposable
        {
            public void Dispose() { }
        }
    }

    private sealed class StubParseFunction(string name, string? result) : IOperationLogParseFunction
    {
        public string Name { get; } = name;

        public ValueTask<string?> ResolveAsync(object? value) => new(result);
    }

    private static (OperationLogActionFilter Filter, RecordingWriter Writer) Build(
        IUnitOfWork? uow = null,
        params IOperationLogParseFunction[] parseFunctions)
    {
        var writer = new RecordingWriter();
        return (new OperationLogActionFilter(
            Committer(writer, uow),
            new FakeCorrelationIdProvider(),
            parseFunctions,
            NullLogger<OperationLogActionFilter>.Instance), writer);
    }

    private static OperationLogCommitter Committer(IOperationLogWriter writer, IUnitOfWork? uow)
    {
        var manager = Substitute.For<IUnitOfWorkManager>();
        manager.Current.Returns(uow);
        return new OperationLogCommitter(writer, manager, NullLogger<OperationLogCommitter>.Instance);
    }

    private static ActionExecutingContext ExecutingContext(string methodName, Type controllerType, object? args = null)
    {
        var method = controllerType.GetMethod(methodName)!;
        var descriptor = new ControllerActionDescriptor
        {
            MethodInfo = method,
            ControllerTypeInfo = controllerType.GetTypeInfo(),
        };
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = "POST";
        httpContext.Request.Path = "/api/app/stub";
        var actionContext = new ActionContext(httpContext, new RouteData(), descriptor);
        var arguments = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (args != null)
        {
            foreach (var kv in (Dictionary<string, object?>)args)
            {
                arguments[kv.Key] = kv.Value;
            }
        }

        return new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), arguments, controllerType);
    }

    private static ActionExecutedContext ExecutedContext(ActionExecutingContext executing, object? resultValue, Exception? exception = null)
    {
        var result = resultValue switch
        {
            IActionResult actionResult => actionResult,
            _ => new ObjectResult(resultValue),
        };
        var executed = new ActionExecutedContext(executing, new List<IFilterMetadata>(), executing.Controller)
        {
            Result = result,
        };
        if (exception != null)
        {
            executed.Exception = exception;
        }

        return executed;
    }

    [Fact]
    public async Task Success_Renders_Immediately_But_Writes_Only_After_Commit()
    {
        var uow = Substitute.For<IUnitOfWork>();
        Func<Task>? completed = null;
        uow.OnCompleted(Arg.Do<Func<Task>>(callback => completed = callback));
        var (filter, writer) = Build(uow);
        var id = Guid.NewGuid();
        var executing = ExecutingContext(nameof(StubController.Create), typeof(StubController),
            new Dictionary<string, object?> { ["id"] = id, ["name"] = "资源A" });

        var result = new StubResult { Value = "rv" };
        await filter.OnActionExecutionAsync(executing, () =>
            Task.FromResult(ExecutedContext(executing, result)));

        writer.Entries.ShouldBeEmpty();
        executing.ActionArguments.Clear();
        result.Value = "已修改";
        await completed.ShouldNotBeNull()();
        writer.Entries.Count.ShouldBe(1);
        var entry = writer.Entries[0];
        entry.Success.ShouldBeTrue();
        entry.BizId.ShouldBe(id.ToString());
        entry.Action.ShouldBe("创建了 资源A（rv）");
        entry.RequestMethod.ShouldBe("POST");
        entry.CorrelationId.ShouldBe(TestCorrelationId);
        entry.Duration.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task Parse_Function_Resolves_Entity_Id_Into_Name()
    {
        var (filter, writer) = Build(null, new StubParseFunction("user", "zhangsan"));
        var executing = ExecutingContext(nameof(StubController.Lock), typeof(StubController),
            new Dictionary<string, object?> { ["id"] = Guid.NewGuid() });

        await filter.OnActionExecutionAsync(executing, () =>
            Task.FromResult(ExecutedContext(executing, null)));

        var entry = writer.Entries.ShouldHaveSingleItem();
        entry.Action.ShouldStartWith("锁定了用户 zhangsan");
    }

    [Fact]
    public async Task Action_Exception_Renders_Fail_Template_With_Error()
    {
        var uow = Substitute.For<IUnitOfWork>();
        var (filter, writer) = Build(uow);
        var id = Guid.NewGuid();
        var executing = ExecutingContext(nameof(StubController.Delete), typeof(StubController),
            new Dictionary<string, object?> { ["id"] = id });

        await filter.OnActionExecutionAsync(executing, () =>
            Task.FromResult(ExecutedContext(executing, null, new InvalidOperationException("业务炸了"))));

        uow.DidNotReceive().OnCompleted(Arg.Any<Func<Task>>());
        var entry = writer.Entries.ShouldHaveSingleItem();
        entry.Success.ShouldBeFalse();
        entry.Action.ShouldStartWith($"删除 {id} 失败：");
        entry.Action.ShouldContain("业务炸了");
        entry.ErrorMessage.ShouldBe("业务炸了");
    }

    [Fact]
    public async Task Next_Throwing_Still_Records_Failure_And_Rethrows()
    {
        var (filter, writer) = Build();
        var id = Guid.NewGuid();
        var executing = ExecutingContext(nameof(StubController.Delete), typeof(StubController),
            new Dictionary<string, object?> { ["id"] = id });

        await Should.ThrowAsync<InvalidOperationException>(() =>
            filter.OnActionExecutionAsync(executing, () => throw new InvalidOperationException("管线炸了")));

        var entry = writer.Entries.ShouldHaveSingleItem();
        entry.Success.ShouldBeFalse();
        entry.ErrorMessage.ShouldBe("管线炸了");
    }

    [Fact]
    public async Task Error_Status_Code_Result_Is_Failure()
    {
        var (filter, writer) = Build(Substitute.For<IUnitOfWork>());
        var executing = ExecutingContext(nameof(StubController.Conflict), typeof(StubController));

        await filter.OnActionExecutionAsync(executing, () =>
            Task.FromResult(ExecutedContext(executing, new ConflictResult())));

        var entry = writer.Entries.ShouldHaveSingleItem();
        entry.Success.ShouldBeFalse();
    }

    [Fact]
    public async Task Class_Level_Attribute_Falls_Back_For_Unannotated_Method()
    {
        var (filter, writer) = Build();
        var executing = ExecutingContext(nameof(ClassLevelController.Ping), typeof(ClassLevelController));

        await filter.OnActionExecutionAsync(executing, () =>
            Task.FromResult(ExecutedContext(executing, null)));

        var entry = writer.Entries.ShouldHaveSingleItem();
        entry.SubType.ShouldBe("类级兜底");
        entry.Action.ShouldBe("类级注解生效");
    }

    [Fact]
    public async Task No_Attribute_Passes_Through_Without_Recording()
    {
        var (filter, writer) = Build();
        var executing = ExecutingContext(nameof(StubController.NoAttribute), typeof(StubController));
        var nextCalled = false;

        await filter.OnActionExecutionAsync(executing, () =>
        {
            nextCalled = true;
            return Task.FromResult(ExecutedContext(executing, null));
        });

        nextCalled.ShouldBeTrue();
        writer.Entries.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Without_Unit_Of_Work_Committer_Awaits_The_Write()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = Substitute.For<IOperationLogWriter>();
        writer.WriteAsync(Arg.Any<OperationLogEntry>()).Returns(pending.Task);
        var write = Committer(writer, null).WriteAsync(new OperationLogEntry { Success = true });
        write.IsCompleted.ShouldBeFalse();
        pending.SetResult();
        await write;
    }

    [Fact]
    public async Task Writer_Failure_After_Commit_Does_Not_Break_The_Response()
    {
        var uow = Substitute.For<IUnitOfWork>();
        Func<Task>? completed = null;
        uow.OnCompleted(Arg.Do<Func<Task>>(callback => completed = callback));
        var failing = Substitute.For<IOperationLogWriter>();
        failing.WriteAsync(Arg.Any<OperationLogEntry>()).Returns(Task.FromException(new InvalidOperationException("日志库炸了")));
        var filter = new OperationLogActionFilter(
            Committer(failing, uow),
            new FakeCorrelationIdProvider(),
            Array.Empty<IOperationLogParseFunction>(),
            NullLogger<OperationLogActionFilter>.Instance);
        var executing = ExecutingContext(nameof(ClassLevelController.Ping), typeof(ClassLevelController));

        await filter.OnActionExecutionAsync(executing, () =>
            Task.FromResult(ExecutedContext(executing, null)));
        await completed.ShouldNotBeNull()();
        await failing.Received(1).WriteAsync(Arg.Is<OperationLogEntry>(entry => entry.Success));
    }
}
