# Message template configuration

The application optionally reads `/etc/jing8956/telegram_bot.ini` at startup. If the file is absent, the built-in configuration defaults remain in effect.

Copy `telegram_bot.ini.example` to `/etc/jing8956/telegram_bot.ini` to customize template paths. The default template directory is `/etc/jing8956/telegram_bot.d`; the Docker image includes the default templates from `Templates/` in that directory.

## INI settings

- `[Paths] MessageTemplateDirectory`: base directory used for relative template paths. Defaults to `/etc/jing8956/telegram_bot.d`.
- `[MessageTemplates]`: optional path for each template. If omitted, the corresponding filename listed below is used.

| Setting | Default file |
| --- | --- |
| `NewMemberChallenge` | `new-member-challenge.txt` |
| `NewMemberBanNotice` | `new-member-ban-notice.txt` |
| `NewMemberSuccess` | `new-member-success.txt` |
| `NewMemberError` | `new-member-error.txt` |
| `LeftMemberChallenge` | `left-member-challenge.txt` |
| `LeftMemberBanNotice` | `left-member-ban-notice.txt` |
| `LeftMemberSuccess` | `left-member-success.txt` |
| `LeftMemberNotMemberNotice` | `left-member-not-member-notice.txt` |
| `LeftMemberError` | `left-member-error.txt` |
| `PingReply` | `ping-reply.txt` |
| `StickerSetNameError` | `sticker-set-name-error.txt` |
| `StickerDownloadProgress` | `sticker-download-progress.txt` |
| `StickerUploadProgress` | `sticker-upload-progress.txt` |
| `StickerDownloadError` | `sticker-download-error.txt` |
| `StickerReplayError` | `sticker-replay-error.txt` |

Template paths may be absolute or relative. Relative paths are combined directly with `MessageTemplateDirectory`; absolute paths are used as-is. Relative paths are not restricted to remain inside the template directory.

If a template file does not exist, the original built-in message is used. This preserves the previous behavior when no external template is installed.

## Placeholders

Templates use literal double-brace placeholders:

- `{{spoilerName}}`, `{{name}}`, `{{userId}}`
- `{{delay}}`, `{{duration}}`
- `{{current}}`, `{{total}}`
- `{{error}}`

Keep Telegram MarkdownV2 markup and escaping valid when editing message content. Template files are UTF-8 text files.

All template files are read once during application startup. Changes made while the process is running take effect after restart.
