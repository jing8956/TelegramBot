using System.Buffers;
using System.Text;
using Telegram.Bot.Types;

namespace TelegramBot.Extensions;

internal static class TelegramUserExtensions
{
    private static readonly SearchValues<char> _enscapeChars = SearchValues.Create([
        '\\', '`', '_', '*', '[', ']', '(', ')', '~', '`', '>', '#', '+', '-', '=', '|', '{', '}', '.', '!'
    ]);

    extension(User user)
    {
        public StringBuilder GetName()
        {
            var builder = new StringBuilder(user.FirstName);

            if (user.LastName is not null)
            {
                builder.Append($" {user.LastName}");
            }

            for (int i = 0; i < builder.Length; i++)
            {
                if (_enscapeChars.Contains(builder[i]))
                {
                    builder.Insert(i++, '\\');
                }
            }

            return builder;
        }

        public StringBuilder GetSpoilerName()
        {
            var builder = GetName(user);

            if (builder.Length <= 2) return builder;

            if (builder[0] == '\\' || char.IsSurrogatePair(builder[0], builder[1]))
            {
                if (builder.Length == 3) return builder;

                if (_enscapeChars.Contains(builder[^1])
                    || char.IsSurrogatePair(builder[^2], builder[^1]))
                {
                    if (builder.Length == 4) return builder;

                    builder.Insert(2, "||");
                    builder.Insert(builder.Length - 2, "||");
                }
                else
                {
                    builder.Insert(2, "||");
                    builder.Insert(builder.Length - 1, "||");
                }

            }
            else
            {
                if (_enscapeChars.Contains(builder[^1])
                    || char.IsSurrogatePair(builder[^2], builder[^1]))
                {
                    if (builder.Length == 3) return builder;

                    builder.Insert(1, "||");
                    builder.Insert(builder.Length - 2, "||");
                }
                else
                {
                    builder.Insert(1, "||");
                    builder.Insert(builder.Length - 1, "||");
                }
            }

            return builder;
        }
    }
}
