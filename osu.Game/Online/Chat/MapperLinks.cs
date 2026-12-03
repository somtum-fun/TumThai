// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Users;

namespace osu.Game.Online.Chat
{
    /// <summary>
    /// TumThai: where a beatmap's mapper name leads. A mapper with an account on this server opens their profile here; a map
    /// from osu! whose mapper has none (the server keeps them as id 0, name only) opens their osu! profile, never a profile
    /// here that only shares the name.
    /// </summary>
    public static class MapperLinks
    {
        public static bool HasLocalAccount(IUser mapper) => mapper.OnlineID > 1 || string.IsNullOrEmpty(mapper.Username);

        public static LinkDetails For(IUser mapper) =>
            HasLocalAccount(mapper)
                ? new LinkDetails(LinkAction.OpenUserProfile, mapper)
                : new LinkDetails(LinkAction.External, $"https://osu.ppy.sh/users/{Uri.EscapeDataString(mapper.Username)}");
    }
}
