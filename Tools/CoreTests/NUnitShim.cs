// Минимальная замена NUnit для офлайн-прогона тестов ядра (в Unity используется настоящий NUnit).
// Поддерживается только то, что используют тесты проекта.
using System;
using System.Collections;
using System.Linq;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class TestFixtureAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class SetUpAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class TestCaseAttribute : Attribute
    {
        public object[] Arguments { get; }
        public TestCaseAttribute(params object[] arguments) => Arguments = arguments;
    }

    public sealed class AssertionException : Exception
    {
        public AssertionException(string message) : base(message) { }
    }

    public static class Assert
    {
        private static void Check(bool ok, string what, string message)
        {
            if (!ok) throw new AssertionException(string.IsNullOrEmpty(message) ? what : $"{what}: {message}");
        }

        public static void AreEqual(object expected, object actual, string message = null) =>
            Check(Equals(expected, actual), $"ожидалось {expected}, получено {actual}", message);

        public static void AreEqual(double expected, double actual, double delta, string message = null) =>
            Check(Math.Abs(expected - actual) <= delta, $"ожидалось {expected} ± {delta}, получено {actual}", message);

        public static void AreNotEqual(object notExpected, object actual, string message = null) =>
            Check(!Equals(notExpected, actual), $"не должно быть {actual}", message);

        public static void IsTrue(bool condition, string message = null) => Check(condition, "ожидалось true", message);
        public static void IsFalse(bool condition, string message = null) => Check(!condition, "ожидалось false", message);
        public static void IsNull(object value, string message = null) => Check(value == null, $"ожидалось null, получено {value}", message);
        public static void IsNotNull(object value, string message = null) => Check(value != null, "ожидалось не null", message);

        public static void Greater<T>(T a, T b, string message = null) where T : IComparable<T> =>
            Check(a.CompareTo(b) > 0, $"{a} должно быть > {b}", message);

        public static void GreaterOrEqual<T>(T a, T b, string message = null) where T : IComparable<T> =>
            Check(a.CompareTo(b) >= 0, $"{a} должно быть >= {b}", message);

        public static void Less<T>(T a, T b, string message = null) where T : IComparable<T> =>
            Check(a.CompareTo(b) < 0, $"{a} должно быть < {b}", message);

        public static void LessOrEqual<T>(T a, T b, string message = null) where T : IComparable<T> =>
            Check(a.CompareTo(b) <= 0, $"{a} должно быть <= {b}", message);

        public static void Fail(string message = null) => Check(false, "Fail", message);

        public static T Throws<T>(TestDelegate code) where T : Exception
        {
            try
            {
                code();
            }
            catch (T e)
            {
                return e;
            }
            catch (Exception e)
            {
                throw new AssertionException($"ожидалось {typeof(T).Name}, брошено {e.GetType().Name}");
            }

            throw new AssertionException($"ожидалось исключение {typeof(T).Name}");
        }
    }

    public delegate void TestDelegate();

    public static class CollectionAssert
    {
        public static void AreEqual(IEnumerable expected, IEnumerable actual, string message = null)
        {
            var e = expected.Cast<object>().ToArray();
            var a = actual.Cast<object>().ToArray();
            if (!e.SequenceEqual(a))
                throw new AssertionException($"коллекции различаются: [{string.Join(", ", e)}] vs [{string.Join(", ", a)}] {message}");
        }
    }
}
