// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;

namespace osu.Game.Online.API.Requests
{
    public class GetUserRequest : APIRequest<APIUser>
    {
        public readonly string Lookup;
        public readonly IRulesetInfo? Ruleset;
        private readonly LookupType lookupType;

        /// <summary>
        /// Gets a user from their ID.
        /// </summary>
        /// <param name="userId">The user to get.</param>
        /// <param name="ruleset">The ruleset to get the user's info for.</param>
        public GetUserRequest(long? userId = null, IRulesetInfo? ruleset = null)
        {
            Lookup = userId.ToString()!;
            lookupType = LookupType.Id;
            Ruleset = ruleset;
        }

        /// <summary>
        /// Gets a user from their username.
        /// </summary>
        /// <param name="username">The user to get.</param>
        /// <param name="ruleset">The ruleset to get the user's info for.</param>
        public GetUserRequest(string username, IRulesetInfo? ruleset = null)
        {
            Lookup = username;
            lookupType = LookupType.Username;
            Ruleset = ruleset;
        }

        /// <summary>
        /// TumThai: the mode to ask for in place of the ruleset's short name (a custom ruleset's slug on the server).
        /// </summary>
        public string? SomtumMode { get; init; }

        /// <summary>
        /// TumThai: optional custom ruleset variant (<c>relax</c> or <c>autopilot</c>).
        /// </summary>
        public string? SomtumVariant { get; init; }

        protected override string Target => $@"users/{Lookup}/{SomtumMode ?? Ruleset?.ShortName}?key={lookupType.ToString().ToLowerInvariant()}{(string.IsNullOrEmpty(SomtumVariant) ? string.Empty : $@"&variant={System.Uri.EscapeDataString(SomtumVariant)}")}";

        private enum LookupType
        {
            Id,
            Username
        }
    }
}
