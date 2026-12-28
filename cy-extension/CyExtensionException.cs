using System.Reflection;

namespace cysirt.foundation
{
    /// <summary>
    /// Extension methods for exceptions.
    /// </summary>
    public static class CyExtensionException
    {
        /// <summary>
        /// Gets the message on one line and without final dot, of the wrapped exception for wrappers without own
        /// information (target invocation, type initialization, aggregate of one).
        /// </summary>
        public static string ToMessage(this Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);

            return Unwrap(exception).Message.ReplaceLineEndings(" ").Trim().TrimEnd('.').TrimEnd();
        }

        private static Exception Unwrap(Exception exception)
        {
            while (true)
            {
                switch (exception)
                {
                    case AggregateException aggregate when aggregate.InnerExceptions.Count == 1:
                        exception = aggregate.InnerExceptions[0];
                        break;

                    case TargetInvocationException { InnerException: { } inner }:
                        exception = inner;
                        break;

                    case TypeInitializationException { InnerException: { } inner }:
                        exception = inner;
                        break;

                    default:
                        return exception;
                }
            }
        }
    }
}
