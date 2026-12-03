// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Users;

namespace osu.Game.Online.Chat
{
    /// <summary>
    /// TumThai: where a beatmap's mapper name leads. A mapper with an account on this server opens their profile here; a map
    /// from osu! whose mapper has none (the server keeps them as id 0, name only) opens their osu! profile, never a profile
    /// here that only shares the name. A set uploaded to this server (id from <see cref="CUSTOM_SET_ID_FLOOR"/>) whose mapper
    /// has no account here isn't from osu!: no link at all.
    /// <para>
    /// A mapper's id in the game isn't proof of an account here: beatmap metadata from the local cache (online.db) carries
    /// osu!'s user ids, and a cached map keeps an id the server has since dropped. So a mapper with an id is checked with
    /// the server when clicked (<see cref="LinkAction.OpenMapperProfile"/>, <see cref="Resolve"/>).
    /// </para>
    /// </summary>
    public static class MapperLinks
    {
        /// <summary>The server's own beatmap sets start here (TomYum's Beatmap.CustomIdFloor).</summary>
        public const int CUSTOM_SET_ID_FLOOR = 10_000_000;

        /// <returns>Null: show the name without a link.</returns>
        public static LinkDetails? For(IUser mapper, int setOnlineId)
        {
            if (mapper.OnlineID > 1)
                return new LinkDetails(LinkAction.OpenMapperProfile, new MapperLinkTarget(mapper, setOnlineId));

            return withoutAccount(mapper, setOnlineId);
        }

        /// <summary>
        /// Where a clicked mapper link goes, once the server said who has the mapper's id (<paramref name="found"/>, null when
        /// nobody does): their profile here only when that account is the mapper (same name, now or before).
        /// </summary>
        /// <returns>Null: nowhere.</returns>
        public static LinkDetails? Resolve(MapperLinkTarget target, APIUser? found)
        {
            if (found != null && isSamePerson(target.Mapper, found))
                return new LinkDetails(LinkAction.OpenUserProfile, found);

            return withoutAccount(target.Mapper, target.SetOnlineId);
        }

        private static LinkDetails? withoutAccount(IUser mapper, int setOnlineId)
        {
            if (string.IsNullOrEmpty(mapper.Username) || setOnlineId >= CUSTOM_SET_ID_FLOOR)
                return null;

            return new LinkDetails(LinkAction.External, $"https://osu.ppy.sh/users/{Uri.EscapeDataString(mapper.Username)}");
        }

        private static bool isSamePerson(IUser mapper, APIUser found) =>
            string.IsNullOrEmpty(mapper.Username)
            || string.Equals(found.Username, mapper.Username, StringComparison.OrdinalIgnoreCase)
            || (found.PreviousUsernames ?? Array.Empty<string>()).Any(name => string.Equals(name, mapper.Username, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A mapper link waiting for the server's answer: the mapper as the map names them, and the map's set.</summary>
    public record MapperLinkTarget(IUser Mapper, int SetOnlineId);
}
