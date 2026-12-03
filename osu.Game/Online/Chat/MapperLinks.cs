// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Users;

namespace osu.Game.Online.Chat
{
    /// <summary>
    /// TumThai: where a beatmap's mapper name leads. A mapper with an account on this server opens their profile here; a map
    /// from osu! whose mapper has none (the server keeps them as id 0, name only) opens their osu! profile, never a profile
    /// here that only shares the name. A set uploaded to this server (id from <see cref="CUSTOM_SET_ID_FLOOR"/>) whose mapper
    /// has no account here isn't from osu!: no link at all.
    /// </summary>
    public static class MapperLinks
    {
        /// <summary>The server's own beatmap sets start here (TomYum's Beatmap.CustomIdFloor).</summary>
        public const int CUSTOM_SET_ID_FLOOR = 10_000_000;

        public static bool HasLocalAccount(IUser mapper) => mapper.OnlineID > 1 || string.IsNullOrEmpty(mapper.Username);

        /// <returns>Null: show the name without a link.</returns>
        public static LinkDetails? For(IUser mapper, int setOnlineId)
        {
            if (HasLocalAccount(mapper))
                return new LinkDetails(LinkAction.OpenUserProfile, mapper);

            return setOnlineId >= CUSTOM_SET_ID_FLOOR
                ? null
                : new LinkDetails(LinkAction.External, $"https://osu.ppy.sh/users/{Uri.EscapeDataString(mapper.Username)}");
        }
    }
}
