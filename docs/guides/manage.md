# The /manage panel

`/manage` is where you change subscriptions, follows and server settings.

## Who can use it

- **Projects** and **Creators** tabs: Administrators and members with the manage role.
- **General** and **Notifications** tabs: Administrators only. For everyone else these tabs are greyed out.
- **Channel** tab (only with `/manage channel:`): Administrators and members with the manage role.

The panel is only visible to you. If someone else clicks its buttons, they get "Only the user who executed the
command can use this". They can run `/manage` themselves.

## One channel only

`/manage channel:#updates` limits the **Projects** and **Creators** tabs to what is sent to that channel. You can pick
any channel from any channel, e.g. run it in a bot commands channel to manage `#mod-updates`.

Pick a **forum** to see the subscriptions in all of its posts. Posts the bot hasn't seen yet (archived before this
feature) show up once the bot has posted an update in them or once `/manage` is opened for the forum.

The extra **Channel** tab sets [channel defaults](#channel-defaults). **All channels** goes back to the whole server.

## Projects

Lists the projects this server is subscribed to.

![Projects tab of /manage](/manage-projects.png)

- **Settings** opens the settings of one subscription. See [Change a subscription](/guides/subscriptions#change-a-subscription).
- **Add project** asks for the project (slug, ID or link) and the channel.

## Creators

Lists the Modrinth users this server follows, with their channel, events and how many of their projects are ignored.

![Creators tab of /manage](/manage-creators.png)

- **Settings** opens the settings of one follow. See [Change a follow](/guides/following#change-a-follow).
- **Follow creator** asks for the user, the channel, an optional new projects channel and the events.

## General

![General tab of /manage](/manage-general.png)

| Setting | What it does |
| --- | --- |
| **Manage role** | Members with this role can subscribe, follow and use the **Projects** and **Creators** tabs. Empty means only Administrators. |
| **Default ping role** | Pinged on every update. Each subscription or follow can use another role instead. Empty means nobody is pinged. |
| **Language** | Language of the bot's messages. By default it follows the server's language in Discord. English is the only language for now. |
| **Subscribe button** | Show or hide the **Subscribe** button under `/search` results. `/random` always shows it. |
| **Old update messages** | Keep only the newest 1 to 50 update messages of each project in its channel. When a new version is posted, the older update messages of that project in that channel are deleted in the background. Empty (default) keeps all. Only messages sent after this setting existed are deleted. |

### Remove everything

**Unsubscribe from all projects** and **Unfollow all creators** remove all subscriptions or all follows of this
server. To confirm, type `unsubscribe` or `unfollow` in the box that opens. This can't be undone.

## Notifications

These settings change how update messages look, the default version filters and download milestones. New project
messages always look the same.

![Notifications tab of /manage](/manage-notifications.png)

| Setting | Options |
| --- | --- |
| **Message style** | **Full** (default): changelog, Minecraft versions, loaders, files and links. **Compact**: project, version and date only. |
| **Changelog style** | **Plain text** (default), **Code block** or **No changelog** |
| **Changelog length** | 100 to 4000 characters, 2000 by default. Longer changelogs are cut and end with a link to Modrinth. |

An update message in **Compact** style:

![Update message in Compact style](/update-compact.png)

For the **Full** style, see [Update messages](/guides/subscriptions#update-messages).

Click **Preview** to see an example message with the current settings. Only you can see it.

### Default filters

Click **Change** next to **Default filters** to set which versions are posted by default for all subscribed projects
and followed creators. Each subscription and follow can still override them in its own settings.

| Setting | What it does |
| --- | --- |
| **Release types** | Which versions are posted by default: Alpha, Beta, Release. All three are on by default. Keep at least one. |
| **Loaders** | Only post versions for these loaders by default. Leave it empty to post all of them. |
| **Game versions** | Only post versions for these Minecraft versions by default, e.g. `1.21.1, 26.3`. `1.21.x` matches every 1.21 version. Leave it empty to post all of them. |

Click **Reset all overrides**, then **Confirm**, to clear custom release, loader and game version filters on all
subscriptions and follows so they use the channel or server defaults again.

### Channel defaults

Run `/manage channel:` with a channel or forum and open the **Channel** tab to set **Release types**, **Loaders** and
**Game versions** for everything sent to that channel. They apply in this order, each filter on its own:

1. The subscription's or follow's own setting
2. The channel's default (for a thread or forum post: the post's own, then the forum's)
3. The server's [default filters](#default-filters)

So a forum with one post per mod can have its own defaults, while a normal text channel keeps the server's.
**Reset channel defaults** removes them again.

### Download milestones

Click **Enable** to post a message when a subscribed or followed project reaches a download milestone. Milestones are
off by default. The other settings show up once they are on:

| Setting | What it does |
| --- | --- |
| **Milestones** | Which milestones are posted: **Standard** (default), **Round** or **Major** |
| **Milestone channel** | Where milestone messages go. Each subscription and follow can override it. Empty means the channel of each subscription or follow. |
| **Milestone ping role** | Pinged on every milestone message. Empty means nobody is pinged. |

See [Download milestones](/guides/milestones) for details.
