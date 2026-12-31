// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Util.Commands;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Host and dedicated-server console command (<c>claim list|info|derelict|dissolve</c>) for
/// inspecting, marking derelict, or dissolving area claims. Remote clients must authenticate via
/// Stationeers' built-in <c>serverrun</c> command.
/// </summary>
internal sealed class ClaimConsoleCommand : CommandBase {
	/// <inheritdoc />
	public override string HelpText =>
		"claim list | info <id> | server <id> [on|off] | derelict <id> | dissolve <id>";

	/// <inheritdoc />
	public override string[] Arguments => new[] { "list", "info", "server", "derelict", "dissolve" };

	/// <inheritdoc />
	public override bool IsLaunchCmd => false;

	/// <inheritdoc />
	public override CommandScope Scope => CommandScope.HostOrSinglePlayer | CommandScope.InGame;

	/// <inheritdoc />
	public override string Execute(string[] args) {
		if (!EnforceScope("claim")) {
			return null;
		}
		if (args == null || args.Length == 0) {
			return HelpText;
		}

		return args[0].ToLowerInvariant() switch {
			"list" => ListClaims(),
			"info" => DescribeClaim(args),
			"server" => ToggleServerClaim(args),
			"derelict" => MarkDerelict(args),
			"dissolve" => DissolveClaim(args),
			_ => HelpText
		};
	}

	/// <summary>Formats a concise summary line for every live claim motherboard in the world.</summary>
	private static string ListClaims() {
		List<ClaimMotherboard> boards = new();
		AreaClaimRegistry.CollectActiveBoards(boards);
		if (boards.Count == 0) {
			return "No claims.";
		}

		StringBuilder sb = new();
		for (int i = 0; i < boards.Count; i++) {
			ClaimMotherboard b = boards[i];
			string name = string.IsNullOrEmpty(b.ClaimName) ? "(unnamed)" : b.ClaimName;
			string tag = b.IsServerClaim ? " [SERVER]" : string.Empty;
			float inactiveHours = b.InactiveSeconds / 3600f;
			sb.AppendLine($"#{b.ClaimId} {name}{tag} | {b.Status} | {b.FlagCount} flags ({b.AreaSquareMeters:0} m²) | {inactiveHours:0.#}h idle");
		}
		return sb.ToString().TrimEnd();
	}

	/// <summary>Formats detailed status, area, power, relay signal, and contest info for a single claim ID.</summary>
	private static string DescribeClaim(string[] args) {
		if (!TryFindBoard(args, out ClaimMotherboard b, out string error)) {
			return error;
		}
		string name = string.IsNullOrEmpty(b.ClaimName) ? "(unnamed)" : b.ClaimName;
		float inactiveHours = b.InactiveSeconds / 3600f;
		string reg = b.RegistrationOpen ? "OPEN" : "CLOSED";
		List<long> detectedRooms = new();
		AreaClaimRegistry.CollectRoomsInClaim(b.ClaimId, detectedRooms);
		return $"Claim #{b.ClaimId} '{name}': Status={b.Status}, ServerClaim={b.IsServerClaim}, Flags={b.FlagCount}, Area={b.AreaSquareMeters:0}m², "
			+ $"Power={b.RequiredPowerWatts:0}W, Signal={b.SatelliteSignal:0.00}, Grace={b.GraceRemainingSeconds:0}s, "
			+ $"Inactive={inactiveHours:0.#}h, Members={b.Members.Count} (Reg={reg}), Rooms={detectedRooms.Count}, Subclaims={b.Subclaims.Count}, ContestedWith=#{b.ContestedWithClaimId}";
	}

	/// <summary>Enables, disables, or toggles infinite uncontestable Server Claim status for a claim ID.</summary>
	private static string ToggleServerClaim(string[] args) {
		if (!TryFindBoard(args, out ClaimMotherboard b, out string error)) {
			return error;
		}
		bool enable = !b.IsServerClaim;
		if (args.Length >= 3) {
			string flag = args[2].ToLowerInvariant();
			if (flag is "on" or "true" or "1") {
				enable = true;
			} else if (flag is "off" or "false" or "0") {
				enable = false;
			} else {
				return "Usage: claim server <claimId> [on|off]";
			}
		}
		AreaClaimNetwork.AdminSetServerClaim(b, enable);
		return enable
			? $"Claim #{b.ClaimId}: server claim enabled."
			: $"Claim #{b.ClaimId}: server claim disabled.";
	}

	/// <summary>Forces a non-server claim into Derelict salvage state immediately.</summary>
	private static string MarkDerelict(string[] args) {
		if (AuthorisedPersonnelConfig.ClaimInactivityExpiryDays <= 0f) {
			return "InactivityExpiryDays is 0. Set it > 0 or use 'claim dissolve <id>'.";
		}
		if (!TryFindBoard(args, out ClaimMotherboard b, out string error)) {
			return error;
		}
		if (b.IsServerClaim) {
			return $"Claim #{b.ClaimId} is a server claim. Run 'claim server {b.ClaimId} off' first.";
		}
		AreaClaimNetwork.AdminMarkDerelict(b);
		return $"Claim #{b.ClaimId} marked derelict.";
	}

	/// <summary>Dissolves a claim and unlocks its motherboard Computer.</summary>
	private static string DissolveClaim(string[] args) {
		if (!TryFindBoard(args, out ClaimMotherboard b, out string error)) {
			return error;
		}
		int id = b.ClaimId;
		AreaClaimNetwork.AdminDissolveBoard(b);
		return $"Claim #{id} dissolved.";
	}

	/// <summary>Parses the second console argument as a Claim ID and resolves the owning <see cref="ClaimMotherboard"/>.</summary>
	private static bool TryFindBoard(string[] args, out ClaimMotherboard board, out string error) {
		board = null;
		if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int claimId) || claimId <= 0) {
			error = "Usage: claim <info|server|derelict|dissolve> <id>";
			return false;
		}
		board = AreaClaimRegistry.FindBoardByClaimId(claimId);
		if (board == null) {
			error = $"Claim #{claimId} not found.";
			return false;
		}
		error = null;
		return true;
	}
}
