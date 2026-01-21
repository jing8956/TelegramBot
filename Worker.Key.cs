using System.Diagnostics.CodeAnalysis;
using Telegram.Bot.Types;

namespace TelegramBot;

internal partial class Worker
{
    private readonly struct Key : IEquatable<Key>
    {
        public required Update Update { get; init; }

        public override bool Equals([NotNullWhen(true)] object? obj)
        {
            if (obj is Key other)
            {
                return Equals(other);
            }

            return false;
        }

        public override int GetHashCode()
        {
            return Update.Id.GetHashCode();
        }

        public bool Equals(Key other)
        {
            return Update.Id == other.Update.Id;
        }

        public static bool operator ==(Key left, Key right)
        {
            return left.Update.Id == right.Update.Id;
        }

        public static bool operator !=(Key left, Key right)
        {
            return left.Update.Id == right.Update.Id;
        }
    }
}
