// A stand-in for the part of NUnit this repository's tests use, with a runner, so the library's tests can run on a
// Linux machine that cannot reach NuGet (tools/linux-check/we_linux.py). Never part of the real build: on Windows
// the tests use the real NUnit. A test file that uses something missing here doesn't compile and is reported as
// left out; add the member here (keeping NUnit's meaning) rather than changing the test.
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework.Constraints;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class TestFixtureAttribute : Attribute
    {
        public object?[] Arguments { get; }
        public TestFixtureAttribute(params object?[] arguments) { Arguments = arguments ?? new object?[] { null }; }
        public string? Description { get; set; }
        public string? Category { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public class TestAttribute : Attribute
    {
        public string? Description { get; set; }
        public object? ExpectedResult { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public class TestCaseAttribute : Attribute
    {
        public object?[] Arguments { get; }
        public TestCaseAttribute(params object?[]? arguments) { Arguments = arguments ?? new object?[] { null }; }
        private object? _expected;
        public bool HasExpectedResult { get; private set; }
        public object? ExpectedResult { get => _expected; set { _expected = value; HasExpectedResult = true; } }
        public string? TestName { get; set; }
        public string? Description { get; set; }
        public string? Category { get; set; }
        public string? Ignore { get; set; }
        public string? IgnoreReason { get; set; }
    }

    [AttributeUsage(AttributeTargets.Method)] public class OneTimeSetUpAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class OneTimeTearDownAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class SetUpAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class TearDownAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
    public class CategoryAttribute : Attribute { public CategoryAttribute(string name) { } }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public class DescriptionAttribute : Attribute { public DescriptionAttribute(string text) { } }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public class OrderAttribute : Attribute { public OrderAttribute(int order) { } }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Assembly)]
    public class NonParallelizableAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public class IgnoreAttribute : Attribute { public string Reason { get; } public IgnoreAttribute(string reason) { Reason = reason; } }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public class ExplicitAttribute : Attribute { public ExplicitAttribute(string? reason = null) { } }

    public delegate void TestDelegate();

    public class ResultStateException : Exception { public ResultStateException(string message) : base(message) { } }
    public class IgnoreException : ResultStateException { public IgnoreException(string message) : base(message) { } }
    public class InconclusiveException : ResultStateException { public InconclusiveException(string message) : base(message) { } }
    public class SuccessException : ResultStateException { public SuccessException(string message) : base(message) { } }
    public class AssertionException : ResultStateException { public AssertionException(string message) : base(message) { } }

    public class TestContext
    {
        public static TestContext CurrentContext { get; } = new();
        public string TestDirectory => AppContext.BaseDirectory;
        public string WorkDirectory => AppContext.BaseDirectory;
        public static TextWriter Out => Console.Out;
        public static TextWriter Progress => Console.Out;
        public static TextWriter Error => Console.Error;
        public static void WriteLine(string? text = "") => Console.WriteLine(text);
        public static void WriteLine(string format, params object?[] args) => Console.WriteLine(format, args);
        public static void Write(string? text) => Console.Write(text);
    }

    public static class Is
    {
        public static ConstraintExpression Not => new ConstraintExpression().Not;
        public static ConstraintExpression All => new ConstraintExpression().All;
        public static Constraint EqualTo(object? expected) => new EqualConstraint(expected);
        public static Constraint True => new ConstraintExpression().True;
        public static Constraint False => new ConstraintExpression().False;
        public static Constraint Null => new ConstraintExpression().Null;
        public static Constraint Empty => new ConstraintExpression().Empty;
        public static Constraint Zero => new ConstraintExpression().Zero;
        public static Constraint Positive => new ConstraintExpression().Positive;
        public static Constraint Negative => new ConstraintExpression().Negative;
        public static Constraint NaN => new ConstraintExpression().NaN;
        public static Constraint Unique => new ConstraintExpression().Unique;
        public static OrderedConstraint Ordered => new();
        public static Constraint GreaterThan(object value) => new ConstraintExpression().GreaterThan(value);
        public static Constraint GreaterThanOrEqualTo(object value) => new ConstraintExpression().GreaterThanOrEqualTo(value);
        public static Constraint AtLeast(object value) => new ConstraintExpression().GreaterThanOrEqualTo(value);
        public static Constraint LessThan(object value) => new ConstraintExpression().LessThan(value);
        public static Constraint LessThanOrEqualTo(object value) => new ConstraintExpression().LessThanOrEqualTo(value);
        public static Constraint AtMost(object value) => new ConstraintExpression().LessThanOrEqualTo(value);
        public static Constraint InRange(object from, object to) => new ConstraintExpression().InRange(from, to);
        public static Constraint SameAs(object? expected) => new ConstraintExpression().SameAs(expected);
        public static Constraint EquivalentTo(IEnumerable expected) => new ConstraintExpression().EquivalentTo(expected);
        public static Constraint SubsetOf(IEnumerable expected) => new ConstraintExpression().SubsetOf(expected);
        public static Constraint TypeOf<T>() => new ConstraintExpression().TypeOf<T>();
        public static Constraint TypeOf(Type type) => new ConstraintExpression().TypeOf(type);
        public static Constraint InstanceOf<T>() => new ConstraintExpression().InstanceOf<T>();
        public static Constraint InstanceOf(Type type) => new ConstraintExpression().InstanceOf(type);
    }

    public static class Has
    {
        public static ConstraintExpression Count => new ConstraintExpression().Count;
        public static ConstraintExpression Length => new ConstraintExpression().Length;
        public static ConstraintExpression Some => new ConstraintExpression().Some;
        public static ConstraintExpression None => new ConstraintExpression().None;
        public static ConstraintExpression All => new ConstraintExpression().All;
        public static ConstraintExpression No => new ConstraintExpression().Not;
        public static ConstraintExpression Exactly(int count) => new ConstraintExpression().Exactly(count);
        public static ConstraintExpression Property(string name) => new ConstraintExpression().Property(name);
        public static ConstraintExpression Message => new ConstraintExpression().Message;
        public static Constraint Member(object? item) => new ConstraintExpression().Contains(item);
    }

    public static class Does
    {
        public static ConstraintExpression Not => new ConstraintExpression().Not;
        public static Constraint Contain(object? item) => new ConstraintExpression().Contains(item);
        public static Constraint StartWith(string text) => new ConstraintExpression().StartsWith(text);
        public static Constraint EndWith(string text) => new ConstraintExpression().EndsWith(text);
        public static Constraint Match(string pattern) => new ConstraintExpression().Matches(pattern);
    }

    public static class Contains
    {
        public static Constraint Item(object? item) => new ConstraintExpression().Contains(item);
        public static Constraint Substring(string text) => new ConstraintExpression().Contains(text);
    }

    public static class Throws
    {
        public static Constraint Exception => new ExceptionConstraint(typeof(Exception), false);
        public static Constraint InvalidOperationException => TypeOf<InvalidOperationException>();
        public static Constraint ArgumentException => TypeOf<ArgumentException>();
        public static Constraint ArgumentNullException => TypeOf<ArgumentNullException>();
        public static Constraint Nothing => new ThrowsNothingConstraint();
        public static Constraint TypeOf<T>() where T : Exception => new ExceptionConstraint(typeof(T), true);
        public static Constraint TypeOf(Type type) => new ExceptionConstraint(type, true);
        public static Constraint InstanceOf<T>() where T : Exception => new ExceptionConstraint(typeof(T), false);
        public static Constraint InstanceOf(Type type) => new ExceptionConstraint(type, false);
    }

    public static class Assert
    {
        public static int Count;
        private static int _multiple;
        private static readonly List<string> Failures = new();

        private static void Report(string text)
        {
            if (_multiple > 0) Failures.Add(text);
            else throw new AssertionException(text);
        }

        private static string Prefix(string? message) => string.IsNullOrEmpty(message) ? "" : message + ": ";

        public static void That(object? actual, Constraint constraint) => That(actual, constraint, (string?)null);

        public static void That(object? actual, Constraint constraint, string? message)
        {
            Count++;
            if (constraint.ExpectsException)
            {
                if (actual is Delegate code) { ThatCode(() => code.DynamicInvoke(), constraint, message); return; }
                Report($"{Prefix(message)}expected {constraint.Describe()}, but was given a value, not code to run");
                return;
            }

            if (!constraint.Matches(actual)) Report($"{Prefix(message)}expected {constraint.Describe()}, was {Show.Value(actual)}");
        }

        public static void That(object? actual, Constraint constraint, Func<string?> message)
        {
            Count++;
            if (!constraint.Matches(actual)) Report($"{Prefix(message())}expected {constraint.Describe()}, was {Show.Value(actual)}");
        }

        public static void That(bool condition) => That(condition, (string?)null);

        public static void That(bool condition, string? message)
        {
            Count++;
            if (!condition) Report($"{Prefix(message)}expected true, was false");
        }

        public static void That(bool condition, Func<string?> message)
        {
            Count++;
            if (!condition) Report($"{Prefix(message())}expected true, was false");
        }

        public static void That(TestDelegate code, Constraint constraint, string? message = null)
        {
            Count++;
            ThatCode(() => code(), constraint, message);
        }

        public static void That<T>(Func<T> code, Constraint constraint, string? message = null)
        {
            Count++;
            if (constraint.ExpectsException) { ThatCode(() => code(), constraint, message); return; }
            var actual = code();
            if (!constraint.Matches(actual)) Report($"{Prefix(message)}expected {constraint.Describe()}, was {Show.Value(actual)}");
        }

        private static void ThatCode(Action code, Constraint constraint, string? message)
        {
            Exception? thrown = null;
            try { code(); }
            catch (TargetInvocationException e) when (e.InnerException != null) { thrown = e.InnerException; }
            catch (Exception e) { thrown = e; }
            if (!constraint.Matches(thrown))
            {
                Report($"{Prefix(message)}expected {constraint.Describe()}, " +
                       (thrown == null ? "but nothing was thrown" : $"but {thrown.GetType().Name} was thrown: {thrown.Message}"));
            }
        }

        public static T Throws<T>(TestDelegate code, string? message = null) where T : Exception =>
            (T)Throws(typeof(T), code, message)!;

        public static Exception? Throws(Type type, TestDelegate code, string? message = null)
        {
            Count++;
            try { code(); }
            catch (Exception e)
            {
                if (e.GetType() == type) return e;
                Report($"{Prefix(message)}expected {type.Name} to be thrown, but {e.GetType().Name} was: {e.Message}");
                return null;
            }

            Report($"{Prefix(message)}expected {type.Name} to be thrown, but nothing was");
            return null;
        }

        public static Exception? Throws(Constraint constraint, TestDelegate code, string? message = null)
        {
            Count++;
            Exception? thrown = null;
            try { code(); } catch (Exception e) { thrown = e; }
            if (!constraint.Matches(thrown)) Report($"{Prefix(message)}expected {constraint.Describe()}, but {(thrown == null ? "nothing was thrown" : thrown.GetType().Name + " was thrown: " + thrown.Message)}");
            return thrown;
        }

        public static T Catch<T>(TestDelegate code, string? message = null) where T : Exception
        {
            Count++;
            try { code(); }
            catch (T e) { return e; }
            catch (Exception e) { Report($"{Prefix(message)}expected a {typeof(T).Name}, but {e.GetType().Name} was thrown: {e.Message}"); return null!; }
            Report($"{Prefix(message)}expected a {typeof(T).Name} to be thrown, but nothing was");
            return null!;
        }

        public static Exception Catch(TestDelegate code, string? message = null) => Catch<Exception>(code, message);

        public static void DoesNotThrow(TestDelegate code, string? message = null)
        {
            Count++;
            try { code(); }
            catch (Exception e) { Report($"{Prefix(message)}expected nothing to be thrown, but {e.GetType().Name} was: {e.Message}"); }
        }

        public static void Multiple(TestDelegate code)
        {
            _multiple++;
            try { code(); }
            finally { _multiple--; }
            if (_multiple == 0 && Failures.Count > 0)
            {
                var text = string.Join("\n  ", Failures);
                Failures.Clear();
                throw new AssertionException(text);
            }
        }

        internal static void Reset() { _multiple = 0; Failures.Clear(); }

        public static void Ignore(string message = "") => throw new IgnoreException(message);
        public static void Inconclusive(string message = "") => throw new InconclusiveException(message);
        public static void Pass(string message = "") => throw new SuccessException(message);
        public static void Fail(string message = "") => throw new AssertionException(message);
    }

    public static class Assume
    {
        public static void That(bool condition, string? message = null) { if (!condition) throw new InconclusiveException(message ?? "assumption not met"); }
        public static void That(object? actual, Constraint constraint, string? message = null) { if (!constraint.Matches(actual)) throw new InconclusiveException(message ?? "assumption not met"); }
    }

    /// <summary>Finds the fixtures in this assembly and runs their tests: `Tests [text]` runs those whose Class.Method contains text.</summary>
    public static class Runner
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            if (args.Length > 0 && args[0] == "--self-test") return SelfTest();
            var filter = args.Length > 0 ? args[0] : null;
            int pass = 0, fail = 0, skip = 0;
            var fixtures = Assembly.GetExecutingAssembly().GetTypes()
                .Where(t => t.IsClass && !t.IsAbstract && !t.IsGenericTypeDefinition && Tests(t).Any())
                .OrderBy(t => t.FullName, StringComparer.Ordinal);
            foreach (var type in fixtures)
            {
                var tests = Tests(type).Where(m => filter == null || $"{type.Name}.{m.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
                if (tests.Count == 0) continue;
                var ignored = type.GetCustomAttribute<IgnoreAttribute>();
                var constructions = type.GetCustomAttributes<TestFixtureAttribute>().Select(a => a.Arguments).DefaultIfEmpty(Array.Empty<object?>()).ToList();
                if (constructions.All(c => c.Length == 0)) constructions = new List<object?[]> { Array.Empty<object?>() };
                foreach (var construct in constructions)
                {
                    if (ignored != null) { skip += tests.Count; Console.WriteLine($"SKIP {type.Name}: {ignored.Reason}"); continue; }
                    object fixture;
                    try
                    {
                        fixture = Activator.CreateInstance(type, Convert(type.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == construct.Length)?.GetParameters(), construct))!;
                        foreach (var m in Marked<OneTimeSetUpAttribute>(type, true)) Invoke(m, fixture, null);
                    }
                    catch (Exception e) when (Unwrap(e) is IgnoreException or InconclusiveException)
                    {
                        skip += tests.Count;
                        Console.WriteLine($"SKIP {type.Name}: {Unwrap(e).Message}");
                        continue;
                    }
                    catch (Exception e)
                    {
                        fail += tests.Count;
                        Console.WriteLine($"FAIL {type.Name} (set-up): {Describe(Unwrap(e))}");
                        continue;
                    }

                    foreach (var method in tests)
                    {
                        var cases = method.GetCustomAttributes<TestCaseAttribute>().ToList();
                        if (cases.Count == 0) Run(type, fixture, method, null, ref pass, ref fail, ref skip);
                        foreach (var testCase in cases) Run(type, fixture, method, testCase, ref pass, ref fail, ref skip);
                    }

                    try { foreach (var m in Marked<OneTimeTearDownAttribute>(type, false)) Invoke(m, fixture, null); }
                    catch (Exception e) { fail++; Console.WriteLine($"FAIL {type.Name} (tear-down): {Describe(Unwrap(e))}"); }
                    (fixture as IDisposable)?.Dispose();
                }
            }

            Console.WriteLine($"{pass} passed, {fail} failed, {skip} skipped, {Assert.Count} assertions");
            return fail == 0 ? 0 : 1;
        }

        /// <summary>
        /// Checks the stand-in against what NUnit does, so that a test passing here means something: each line is a
        /// constraint, a value, and whether NUnit accepts it.
        /// </summary>
        private static int SelfTest()
        {
            var two = new List<int> { 1, 2 };
            var words = new[] { "alpha", "beta" };
            var checks = new (string Name, Constraint Constraint, object? Actual, bool Expected)[]
            {
                ("int equals long", Is.EqualTo(5L), 5, true),
                ("int differs", Is.EqualTo(6), 5, false),
                ("int is not its text", Is.EqualTo("5"), 5, false),
                ("text is case sensitive", Is.EqualTo("a"), "A", false),
                ("text ignoring case", Is.EqualTo("a").IgnoreCase, "A", true),
                ("array equals list", Is.EqualTo(new[] { 1, 2 }), two, true),
                ("array differs from list", Is.EqualTo(new[] { 1, 3 }), two, false),
                ("shorter array differs", Is.EqualTo(new[] { 1 }), two, false),
                ("within tolerance", Is.EqualTo(1.0).Within(0.1), 1.05, true),
                ("outside tolerance", Is.EqualTo(1.0).Within(0.1), 1.2, false),
                ("not equal", Is.Not.EqualTo(5), 5, false),
                ("null is null", Is.Null, null, true),
                ("text is not null", Is.Null, "x", false),
                ("not null", Is.Not.Null, null, false),
                ("true", Is.True, true, true),
                ("false is not true", Is.True, false, false),
                ("1 is not true", Is.True, 1, false),
                ("empty text", Is.Empty, "", true),
                ("list is not empty", Is.Empty, two, false),
                ("not empty", Is.Not.Empty, two, true),
                ("zero", Is.Zero, 0L, true),
                ("one is not zero", Is.Zero, 1, false),
                ("greater", Is.GreaterThan(3), 4, true),
                ("equal is not greater", Is.GreaterThan(3), 3, false),
                ("at least", Is.GreaterThanOrEqualTo(3), 3, true),
                ("less", Is.LessThan(3), 3, false),
                ("at most", Is.LessThanOrEqualTo(3.0), 3, true),
                ("in range", Is.InRange(1, 3), 3, true),
                ("out of range", Is.InRange(1, 3), 4, false),
                ("and, both", Is.GreaterThan(1).And.LessThan(5), 3, true),
                ("and, one", Is.GreaterThan(1).And.LessThan(5), 7, false),
                ("or", Is.EqualTo(1).Or.EqualTo(7), 7, true),
                ("same object", Is.SameAs(two), two, true),
                ("equal but not same", Is.SameAs(new List<int> { 1, 2 }), two, false),
                ("equivalent", Is.EquivalentTo(new[] { 2, 1 }), two, true),
                ("not equivalent", Is.EquivalentTo(new[] { 2, 2 }), two, false),
                ("subset", Is.SubsetOf(new[] { 3, 2, 1 }), two, true),
                ("not a subset", Is.SubsetOf(new[] { 3, 2 }), two, false),
                ("ordered", Is.Ordered, two, true),
                ("not ordered", Is.Ordered, new[] { 2, 1 }, false),
                ("all null", Is.All.Null, new object?[] { null, null }, true),
                ("not all null", Is.All.Null, new object?[] { null, 1 }, false),
                ("text contains", Does.Contain("et"), "beta", true),
                ("text doesn't contain", Does.Contain("x"), "beta", false),
                ("list contains", Does.Contain("beta"), words, true),
                ("list has no part of an item", Does.Contain("et"), words, false),
                ("does not contain", Does.Not.Contain("x"), "beta", true),
                ("starts with", Does.StartWith("be"), "beta", true),
                ("ends with", Does.EndWith("be"), "beta", false),
                ("count", Has.Count.EqualTo(2), two, true),
                ("wrong count", Has.Count.EqualTo(3), two, false),
                ("length", Has.Length.EqualTo(2), words, true),
                ("some item contains", Has.Some.Contains("et"), words, true),
                ("no item starts with", Has.None.StartsWith("x"), words, true),
                ("some item starts with", Has.None.StartsWith("al"), words, false),
                ("all items equal", Has.All.EqualTo(1), two, false),
            };
            var wrong = checks.Where(c => c.Constraint.Matches(c.Actual) != c.Expected).Select(c => c.Name).ToList();

            bool Fails(Action assertion)
            {
                try { assertion(); return false; }
                catch (AssertionException) { return true; }
            }

            TestDelegate throws = () => throw new InvalidOperationException("bad thing");
            TestDelegate quiet = () => { };
            if (!Fails(() => Assert.That(1, Is.EqualTo(2)))) wrong.Add("a failed Assert.That must throw");
            if (Fails(() => Assert.That(1, Is.EqualTo(1)))) wrong.Add("a passing Assert.That must not throw");
            if (Fails(() => Assert.That(throws, Throws.InvalidOperationException))) wrong.Add("Throws, right type");
            if (!Fails(() => Assert.That(throws, Throws.ArgumentException))) wrong.Add("Throws, wrong type");
            if (!Fails(() => Assert.That(quiet, Throws.InvalidOperationException))) wrong.Add("Throws, nothing thrown");
            if (Fails(() => Assert.That(throws, Throws.InvalidOperationException.With.Message.Contains("bad")))) wrong.Add("Throws with message");
            if (!Fails(() => Assert.That(throws, Throws.InvalidOperationException.With.Message.Contains("good")))) wrong.Add("Throws with wrong message");
            if (Fails(() => Assert.That(throws, Throws.InstanceOf<SystemException>()))) wrong.Add("Throws.InstanceOf takes a derived type");
            if (!Fails(() => Assert.That(throws, Throws.TypeOf<SystemException>()))) wrong.Add("Throws.TypeOf wants the exact type");
            if (Fails(() => Assert.Throws<InvalidOperationException>(throws))) wrong.Add("Assert.Throws, right type");
            if (!Fails(() => Assert.Throws<SystemException>(throws))) wrong.Add("Assert.Throws wants the exact type");
            if (!Fails(() => Assert.Throws<InvalidOperationException>(quiet))) wrong.Add("Assert.Throws, nothing thrown");
            if (!Fails(() => Assert.DoesNotThrow(throws))) wrong.Add("Assert.DoesNotThrow");
            if (!Fails(() => Assert.That(false))) wrong.Add("Assert.That(false)");
            if (!Fails(() => Assert.Multiple(() => { Assert.That(1, Is.EqualTo(2)); Assert.That(1, Is.EqualTo(1)); }))) wrong.Add("Assert.Multiple reports a failure");

            foreach (var name in wrong) Console.WriteLine("stand-in self-test FAILED: " + name);
            Console.WriteLine($"stand-in self-test: {checks.Length + 15 - wrong.Count} of {checks.Length + 15} checks agree with NUnit");
            return wrong.Count == 0 ? 0 : 1;
        }

        private static IEnumerable<MethodInfo> Tests(Type type) =>
            type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null || m.GetCustomAttributes<TestCaseAttribute>().Any())
                .OrderBy(m => m.MetadataToken);

        /// <summary>Set-up methods run base class first, tear-down methods derived class first, as in NUnit.</summary>
        private static IEnumerable<MethodInfo> Marked<T>(Type type, bool baseFirst) where T : Attribute
        {
            var chain = new List<Type>();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType) chain.Add(t);
            if (baseFirst) chain.Reverse();
            return chain.SelectMany(t => t.GetMethods(Any | BindingFlags.DeclaredOnly).Where(m => m.GetCustomAttribute<T>() != null));
        }

        private static object? Invoke(MethodInfo method, object fixture, object?[]? arguments)
        {
            var result = method.Invoke(method.IsStatic ? null : fixture, arguments);
            if (result is System.Threading.Tasks.Task task)
            {
                task.GetAwaiter().GetResult();
                var property = task.GetType().GetProperty("Result");
                return property != null && task.GetType().IsGenericType ? property.GetValue(task) : null;
            }

            return result;
        }

        private static void Run(Type type, object fixture, MethodInfo method, TestCaseAttribute? testCase, ref int pass, ref int fail, ref int skip)
        {
            var name = $"{type.Name}.{method.Name}" + (testCase == null ? "" : "(" + string.Join(", ", testCase.Arguments.Select(Show.Value)) + ")");
            var reason = method.GetCustomAttribute<IgnoreAttribute>()?.Reason ?? testCase?.Ignore ?? testCase?.IgnoreReason;
            if (reason != null || method.GetCustomAttribute<ExplicitAttribute>() != null)
            {
                skip++;
                Console.WriteLine($"SKIP {name}: {reason ?? "explicit"}");
                return;
            }

            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Reset();
            var setUp = false;
            try
            {
                foreach (var m in Marked<SetUpAttribute>(type, true)) Invoke(m, fixture, null);
                setUp = true;
                var result = Invoke(method, fixture, Convert(method.GetParameters(), testCase?.Arguments ?? Array.Empty<object?>()));
                var expected = testCase is { HasExpectedResult: true } ? (true, testCase.ExpectedResult)
                    : method.GetCustomAttribute<TestAttribute>()?.ExpectedResult is { } value ? (true, value) : (false, null);
                if (expected.Item1) Assert.That(result, Is.EqualTo(expected.Item2), "the test's result");
                pass++;
                Console.WriteLine($"ok   {name} ({watch.ElapsedMilliseconds} ms)");
            }
            catch (Exception e)
            {
                var inner = Unwrap(e);
                if (inner is SuccessException) { pass++; Console.WriteLine($"ok   {name} ({watch.ElapsedMilliseconds} ms)"); }
                else if (inner is IgnoreException or InconclusiveException) { skip++; Console.WriteLine($"SKIP {name}: {inner.Message}"); }
                else { fail++; Console.WriteLine($"FAIL {name}: {Describe(inner)}"); }
            }
            finally
            {
                if (setUp)
                {
                    try { foreach (var m in Marked<TearDownAttribute>(type, false)) Invoke(m, fixture, null); }
                    catch (Exception e) { fail++; Console.WriteLine($"FAIL {name} (tear-down): {Describe(Unwrap(e))}"); }
                }
            }
        }

        private static Exception Unwrap(Exception e)
        {
            while (e is TargetInvocationException or AggregateException && e.InnerException != null) e = e.InnerException;
            return e;
        }

        private static string Describe(Exception e)
        {
            var where = string.Join("\n", (e.StackTrace ?? "").Split('\n').Where(l => !l.Contains("NUnit.Framework.")).Take(4));
            return e is AssertionException ? $"{e.Message}\n{where}" : $"{e.GetType().Name}: {e.Message}\n{where}";
        }

        /// <summary>Fits a test case's arguments to the method's parameters the way NUnit does.</summary>
        private static object?[] Convert(ParameterInfo[]? parameters, object?[] given)
        {
            if (parameters == null) return given;

            // One array parameter given loose items (C# spreads `new string[] { .. }` over a params object[]).
            if (parameters.Length == 1 && parameters[0].ParameterType.IsArray &&
                !(given.Length == 1 && (given[0] == null || parameters[0].ParameterType.IsInstanceOfType(given[0]))))
            {
                var element = parameters[0].ParameterType.GetElementType()!;
                var array = Array.CreateInstance(element, given.Length);
                for (var i = 0; i < given.Length; i++) array.SetValue(Fit(given[i], element), i);
                return new object?[] { array };
            }

            var result = new object?[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                if (i < given.Length) result[i] = Fit(given[i], parameters[i].ParameterType);
                else if (parameters[i].HasDefaultValue) result[i] = parameters[i].DefaultValue;
                else throw new ArgumentException($"The test case gives {given.Length} argument(s) for {parameters.Length} parameter(s).");
            }

            return result;
        }

        private static object? Fit(object? value, Type type)
        {
            if (value == null || type.IsInstanceOfType(value)) return value;
            var target = Nullable.GetUnderlyingType(type) ?? type;
            if (target.IsEnum) return Enum.ToObject(target, value);
            if (target == typeof(decimal) && value is string text) return decimal.Parse(text, CultureInfo.InvariantCulture);
            return value is IConvertible ? System.Convert.ChangeType(value, target, CultureInfo.InvariantCulture) : value;
        }
    }
}

namespace NUnit.Framework.Constraints
{
    internal static class Show
    {
        public static string Value(object? value) => value switch
        {
            null => "null",
            string text => "\"" + (text.Length > 300 ? text[..300] + "..." : text) + "\"",
            char c => "'" + c + "'",
            IEnumerable items => "[" + string.Join(", ", items.Cast<object?>().Take(40).Select(Value)) + (items.Cast<object?>().Skip(40).Any() ? ", ..." : "") + "]",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
    }

    internal static class Compare
    {
        public static bool IsNumber(object? value) => value is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;

        /// <summary>NUnit's equality: numbers by value whatever their type, collections item by item, dictionaries by key.</summary>
        public static bool AreEqual(object? a, object? b, double? tolerance, bool ignoreCase)
        {
            if (a == null || b == null) return a == null && b == null;
            if (IsNumber(a) && IsNumber(b))
            {
                if (tolerance.HasValue) return Math.Abs(ToDouble(a) - ToDouble(b)) <= tolerance.Value;
                if (a is float or double || b is float or double) return ToDouble(a).Equals(ToDouble(b));
                return System.Convert.ToDecimal(a, CultureInfo.InvariantCulture) == System.Convert.ToDecimal(b, CultureInfo.InvariantCulture);
            }

            if (a is string x && b is string y) return string.Equals(x, y, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            if (a is string || b is string) return false;
            if (a is IDictionary da && b is IDictionary db)
            {
                if (da.Count != db.Count) return false;
                foreach (DictionaryEntry entry in da)
                {
                    if (!db.Contains(entry.Key) || !AreEqual(entry.Value, db[entry.Key], tolerance, ignoreCase)) return false;
                }

                return true;
            }

            if (a is IEnumerable ea && b is IEnumerable eb)
            {
                var ia = ea.GetEnumerator();
                var ib = eb.GetEnumerator();
                while (true)
                {
                    bool more = ia.MoveNext(), other = ib.MoveNext();
                    if (more != other) return false;
                    if (!more) return true;
                    if (!AreEqual(ia.Current, ib.Current, tolerance, ignoreCase)) return false;
                }
            }

            return a.Equals(b);
        }

        public static double ToDouble(object value) => System.Convert.ToDouble(value, CultureInfo.InvariantCulture);

        public static int Order(object? a, object? b)
        {
            if (IsNumber(a) && IsNumber(b))
            {
                return a is float or double || b is float or double
                    ? ToDouble(a!).CompareTo(ToDouble(b!))
                    : System.Convert.ToDecimal(a, CultureInfo.InvariantCulture).CompareTo(System.Convert.ToDecimal(b, CultureInfo.InvariantCulture));
            }

            if (a is IComparable comparable) return comparable.CompareTo(b);
            throw new ArgumentException($"{Show.Value(a)} can't be compared with {Show.Value(b)}.");
        }
    }

    public abstract class Constraint
    {
        public abstract bool Matches(object? actual);
        public abstract string Describe();

        /// <summary>True for Throws.* constraints: the actual value is code to run, and what it throws is matched.</summary>
        public virtual bool ExpectsException => false;

        public ConstraintExpression And => new(next => new AndConstraint(this, next));
        public ConstraintExpression Or => new(next => new OrConstraint(this, next));
        public ConstraintExpression With => And;

        public virtual Constraint Within(double tolerance) => throw new InvalidOperationException("Within needs an EqualTo.");
        public virtual Constraint IgnoreCase => throw new InvalidOperationException("IgnoreCase needs an EqualTo or a text constraint.");
    }

    public abstract class WrappingConstraint : Constraint
    {
        protected Constraint Inner;
        protected WrappingConstraint(Constraint inner) { Inner = inner; }
        public override bool ExpectsException => Inner.ExpectsException;
        public override Constraint Within(double tolerance) { Inner = Inner.Within(tolerance); return this; }
        public override Constraint IgnoreCase { get { Inner = Inner.IgnoreCase; return this; } }
    }

    public sealed class EqualConstraint : Constraint
    {
        private readonly object? _expected;
        private double? _tolerance;
        private bool _ignoreCase;
        public EqualConstraint(object? expected) { _expected = expected; }
        public override Constraint Within(double tolerance) { _tolerance = tolerance; return this; }
        public override Constraint IgnoreCase { get { _ignoreCase = true; return this; } }
        public override bool Matches(object? actual) => Compare.AreEqual(actual, _expected, _tolerance, _ignoreCase);
        public override string Describe() => Show.Value(_expected) + (_tolerance.HasValue ? " +/- " + Show.Value(_tolerance.Value) : "");
    }

    public sealed class PredicateConstraint : Constraint
    {
        private readonly Func<object?, bool> _matches;
        private readonly string _description;
        private readonly Func<bool, PredicateConstraint>? _withCase;
        public PredicateConstraint(Func<object?, bool> matches, string description, Func<bool, PredicateConstraint>? withCase = null)
        {
            _matches = matches;
            _description = description;
            _withCase = withCase;
        }

        public override bool Matches(object? actual)
        {
            try { return _matches(actual); }
            catch (Exception e) when (e is InvalidCastException or ArgumentException or FormatException or NullReferenceException) { return false; }
        }

        public override string Describe() => _description;
        public override Constraint IgnoreCase => _withCase != null ? _withCase(true) : base.IgnoreCase;
    }

    public sealed class NotConstraint : WrappingConstraint
    {
        public NotConstraint(Constraint inner) : base(inner) { }
        public override bool Matches(object? actual) => Inner.ExpectsException ? actual != null && !Inner.Matches(actual) : !Inner.Matches(actual);
        public override string Describe() => "not " + Inner.Describe();
    }

    public sealed class AndConstraint : WrappingConstraint
    {
        private readonly Constraint _left;
        public AndConstraint(Constraint left, Constraint right) : base(right) { _left = left; }
        public override bool ExpectsException => _left.ExpectsException;
        public override bool Matches(object? actual) => _left.Matches(actual) && Inner.Matches(actual);
        public override string Describe() => _left.Describe() + " and " + Inner.Describe();
    }

    public sealed class OrConstraint : WrappingConstraint
    {
        private readonly Constraint _left;
        public OrConstraint(Constraint left, Constraint right) : base(right) { _left = left; }
        public override bool ExpectsException => _left.ExpectsException;
        public override bool Matches(object? actual) => _left.Matches(actual) || Inner.Matches(actual);
        public override string Describe() => _left.Describe() + " or " + Inner.Describe();
    }

    /// <summary>Applies a constraint to something taken from the actual value: a property, or each of its items.</summary>
    public sealed class MappedConstraint : WrappingConstraint
    {
        private readonly Func<object?, Constraint, bool> _matches;
        private readonly string _prefix;
        public MappedConstraint(Constraint inner, string prefix, Func<object?, Constraint, bool> matches) : base(inner)
        {
            _prefix = prefix;
            _matches = matches;
        }

        public override bool ExpectsException => false;
        public override bool Matches(object? actual)
        {
            try { return _matches(actual, Inner); }
            catch (Exception e) when (e is InvalidCastException or ArgumentException or NullReferenceException) { return false; }
        }

        public override string Describe() => _prefix + " " + Inner.Describe();
    }

    public sealed class OrderedConstraint : Constraint
    {
        private bool _descending;
        public OrderedConstraint Ascending { get { _descending = false; return this; } }
        public OrderedConstraint Descending { get { _descending = true; return this; } }
        public override bool Matches(object? actual)
        {
            if (actual is not IEnumerable items) return false;
            object? previous = null;
            var first = true;
            foreach (var item in items)
            {
                if (!first && (_descending ? Compare.Order(previous, item) < 0 : Compare.Order(previous, item) > 0)) return false;
                previous = item;
                first = false;
            }

            return true;
        }

        public override string Describe() => _descending ? "in descending order" : "in ascending order";
    }

    public sealed class ExceptionConstraint : Constraint
    {
        private readonly Type _type;
        private readonly bool _exact;
        public ExceptionConstraint(Type type, bool exact) { _type = type; _exact = exact; }
        public override bool ExpectsException => true;
        public override bool Matches(object? actual) => actual is Exception e && (_exact ? e.GetType() == _type : _type.IsInstanceOfType(e));
        public override string Describe() => (_exact ? "" : "a kind of ") + _type.Name + " to be thrown";
    }

    public sealed class ThrowsNothingConstraint : Constraint
    {
        public override bool ExpectsException => true;
        public override bool Matches(object? actual) => actual == null;
        public override string Describe() => "nothing to be thrown";
    }

    /// <summary>The words that can follow Is., Has., Does., .And, .Or and .With, up to the one that names a constraint.</summary>
    public sealed class ConstraintExpression
    {
        private readonly Func<Constraint, Constraint> _wrap;
        public ConstraintExpression() : this(c => c) { }
        public ConstraintExpression(Func<Constraint, Constraint> wrap) { _wrap = wrap; }

        private ConstraintExpression Then(Func<Constraint, Constraint> inner) => new(c => _wrap(inner(c)));
        private Constraint End(Constraint constraint) => _wrap(constraint);
        private Constraint End(Func<object?, bool> matches, string description) => _wrap(new PredicateConstraint(matches, description));

        private static IEnumerable<object?> ItemsOf(object? actual) =>
            actual is IEnumerable items and not string ? items.Cast<object?>() : throw new ArgumentException("not a collection");

        private static object? Member(object? actual, string name)
        {
            if (actual == null) throw new ArgumentException("null");
            if (name is "Count" or "Length")
            {
                if (actual is string text) return text.Length;
                if (actual is Array array) return array.Length;
                if (actual is ICollection collection) return collection.Count;
            }

            var property = actual.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property != null) return property.GetValue(actual);
            if (name is "Count" or "Length" && actual is IEnumerable items) return items.Cast<object?>().Count();
            throw new ArgumentException($"no property {name}");
        }

        // Words that lead on to another.
        public ConstraintExpression Not => Then(c => new NotConstraint(c));
        public ConstraintExpression No => Not;
        public ConstraintExpression All => Then(c => new MappedConstraint(c, "all items", (a, inner) => ItemsOf(a).All(inner.Matches)));
        public ConstraintExpression Some => Then(c => new MappedConstraint(c, "some item", (a, inner) => ItemsOf(a).Any(inner.Matches)));
        public ConstraintExpression None => Then(c => new MappedConstraint(c, "no item", (a, inner) => !ItemsOf(a).Any(inner.Matches)));
        public ConstraintExpression Exactly(int count) => Then(c => new MappedConstraint(c, $"exactly {count} item(s)", (a, inner) => ItemsOf(a).Count(inner.Matches) == count));
        public ConstraintExpression Count => Property("Count");
        public ConstraintExpression Length => Property("Length");
        public ConstraintExpression Message => Property("Message");
        public ConstraintExpression InnerException => Property("InnerException");
        public ConstraintExpression Property(string name) => Then(c => new MappedConstraint(c, name, (a, inner) => inner.Matches(Member(a, name))));
        public ConstraintExpression With => this;
        public ConstraintExpression Items => this;

        // Words that name a constraint.
        public Constraint EqualTo(object? expected) => End(new EqualConstraint(expected));
        public Constraint True => End(a => a is true, "true");
        public Constraint False => End(a => a is false, "false");
        public Constraint Null => End(a => a == null, "null");
        public Constraint Empty => End(a => a is string text ? text.Length == 0 : !ItemsOf(a).Any(), "empty");
        public Constraint Zero => End(a => Compare.IsNumber(a) && Compare.ToDouble(a!) == 0, "zero");
        public Constraint Positive => End(a => Compare.IsNumber(a) && Compare.ToDouble(a!) > 0, "positive");
        public Constraint Negative => End(a => Compare.IsNumber(a) && Compare.ToDouble(a!) < 0, "negative");
        public Constraint NaN => End(a => a is double d ? double.IsNaN(d) : a is float f && float.IsNaN(f), "NaN");
        public Constraint Unique => End(a => { var items = ItemsOf(a).ToList(); return !items.Where((item, i) => items.Skip(i + 1).Any(other => Compare.AreEqual(item, other, null, false))).Any(); }, "all items unique");
        public Constraint Ordered => End(new OrderedConstraint());
        public Constraint GreaterThan(object value) => End(a => a != null && Compare.Order(a, value) > 0, "greater than " + Show.Value(value));
        public Constraint GreaterThanOrEqualTo(object value) => End(a => a != null && Compare.Order(a, value) >= 0, "at least " + Show.Value(value));
        public Constraint AtLeast(object value) => GreaterThanOrEqualTo(value);
        public Constraint LessThan(object value) => End(a => a != null && Compare.Order(a, value) < 0, "less than " + Show.Value(value));
        public Constraint LessThanOrEqualTo(object value) => End(a => a != null && Compare.Order(a, value) <= 0, "at most " + Show.Value(value));
        public Constraint AtMost(object value) => LessThanOrEqualTo(value);
        public Constraint InRange(object from, object to) => End(a => a != null && Compare.Order(a, from) >= 0 && Compare.Order(a, to) <= 0, $"in the range {Show.Value(from)} to {Show.Value(to)}");
        public Constraint SameAs(object? expected) => End(a => ReferenceEquals(a, expected), "the same object as " + Show.Value(expected));
        public Constraint TypeOf<T>() => TypeOf(typeof(T));
        public Constraint TypeOf(Type type) => End(a => a != null && a.GetType() == type, "of type " + type.Name);
        public Constraint InstanceOf<T>() => InstanceOf(typeof(T));
        public Constraint InstanceOf(Type type) => End(a => type.IsInstanceOfType(a), "an instance of " + type.Name);

        public Constraint EquivalentTo(IEnumerable expected) => End(a =>
        {
            var left = ItemsOf(a).ToList();
            var right = expected.Cast<object?>().ToList();
            if (left.Count != right.Count) return false;
            foreach (var item in left)
            {
                var at = right.FindIndex(other => Compare.AreEqual(item, other, null, false));
                if (at < 0) return false;
                right.RemoveAt(at);
            }

            return true;
        }, "equivalent to " + Show.Value(expected));

        public Constraint SubsetOf(IEnumerable expected) => End(a =>
        {
            var right = expected.Cast<object?>().ToList();
            foreach (var item in ItemsOf(a))
            {
                var at = right.FindIndex(other => Compare.AreEqual(item, other, null, false));
                if (at < 0) return false;
                right.RemoveAt(at);
            }

            return true;
        }, "a subset of " + Show.Value(expected));

        /// <summary>Text containing text, or a collection containing an item.</summary>
        public Constraint Contains(object? expected) => End(Containing(expected, false));
        public Constraint Contain(object? expected) => Contains(expected);
        public Constraint Member(object? expected) => Contains(expected);

        private static PredicateConstraint Containing(object? expected, bool ignoreCase) => new(
            a => a is string text
                ? expected is string part && text.Contains(part, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                : ItemsOf(a).Any(item => Compare.AreEqual(item, expected, null, ignoreCase)),
            "containing " + Show.Value(expected), withCase => Containing(expected, withCase));

        private static PredicateConstraint Text(string expected, string words, Func<string, string, StringComparison, bool> test, bool ignoreCase) => new(
            a => a is string text && test(text, expected, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal),
            words + " " + Show.Value(expected), withCase => Text(expected, words, test, withCase));

        public Constraint StartsWith(string expected) => End(Text(expected, "starting with", (text, part, how) => text.StartsWith(part, how), false));
        public Constraint StartWith(string expected) => StartsWith(expected);
        public Constraint EndsWith(string expected) => End(Text(expected, "ending with", (text, part, how) => text.EndsWith(part, how), false));
        public Constraint EndWith(string expected) => EndsWith(expected);
        public Constraint Matches(string pattern) => End(a => a is string text && Regex.IsMatch(text, pattern), "matching " + Show.Value(pattern));
        public Constraint Match(string pattern) => Matches(pattern);

        // Throws.X.With.InnerException.TypeOf<Y>() and the like.
        public Constraint InvalidOperationException => TypeOf(typeof(InvalidOperationException));
        public Constraint ArgumentException => TypeOf(typeof(ArgumentException));
    }
}
