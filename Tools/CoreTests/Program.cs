using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace PocketHex.CoreTestsRunner
{
    /// <summary>Находит [Test]/[TestCase] методы и прогоняет их. Код выхода 1 — если есть падения.</summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string filter = args.FirstOrDefault();
            int passed = 0, failed = 0;
            var sw = Stopwatch.StartNew();

            var fixtures = typeof(Program).Assembly.GetTypes()
                .Where(t => t.GetCustomAttribute<TestFixtureAttribute>() != null)
                .OrderBy(t => t.Name);

            foreach (var fixture in fixtures)
            {
                var setUp = fixture.GetMethods().FirstOrDefault(m => m.GetCustomAttribute<SetUpAttribute>() != null);
                foreach (var method in fixture.GetMethods(BindingFlags.Public | BindingFlags.Instance).OrderBy(m => m.MetadataToken))
                {
                    var cases = method.GetCustomAttributes<TestCaseAttribute>().Select(c => c.Arguments).ToList();
                    if (method.GetCustomAttribute<TestAttribute>() != null && cases.Count == 0) cases.Add(Array.Empty<object>());

                    foreach (var arguments in cases)
                    {
                        string name = $"{fixture.Name}.{method.Name}" + (arguments.Length > 0 ? $"({string.Join(", ", arguments)})" : "");
                        if (filter != null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            var instance = Activator.CreateInstance(fixture);
                            setUp?.Invoke(instance, null);
                            var converted = method.GetParameters()
                                .Select((p, i) => Convert.ChangeType(arguments[i], p.ParameterType))
                                .ToArray();
                            method.Invoke(instance, converted);
                            passed++;
                            Console.WriteLine($"  ok   {name}");
                        }
                        catch (TargetInvocationException e)
                        {
                            failed++;
                            Console.WriteLine($"  FAIL {name}\n       {e.InnerException?.Message}");
                        }
                    }
                }
            }

            Console.WriteLine($"\npassed={passed} failed={failed} ({sw.ElapsedMilliseconds} ms)");
            return failed > 0 ? 1 : 0;
        }
    }
}
