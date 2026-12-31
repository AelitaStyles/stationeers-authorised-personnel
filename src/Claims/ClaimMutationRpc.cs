// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Cysharp.Threading.Tasks;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace AuthorisedPersonnel.Claims;

/// <summary>Authoritative server outcome returned to a Claim terminal after a mutation request.</summary>
public readonly struct ClaimActionOutcome {
	/// <summary><c>true</c> when the host validated and applied the mutation.</summary>
	public readonly bool Accepted;

	/// <summary>Concise uppercase status label for the terminal's transient status banner.</summary>
	public readonly string Message;

	/// <summary><c>true</c> when an accepted action should display in amber warning colour rather than green.</summary>
	public readonly bool IsWarning;

	public ClaimActionOutcome(bool accepted, string message, bool isWarning = false) {
		Accepted = accepted;
		Message = message ?? string.Empty;
		IsWarning = isWarning;
	}

	/// <summary>Creates an accepted outcome.</summary>
	public static ClaimActionOutcome Ok(string message, bool isWarning = false) => new(true, message, isWarning);

	/// <summary>Creates a rejected outcome.</summary>
	public static ClaimActionOutcome Fail(string message) => new(false, message, isWarning: false);
}

/// <summary>Claim terminal mutation kinds dispatched via <see cref="ClaimMutationRpc"/>.</summary>
public enum ClaimMutationKind : byte {
	SetConfig = 0,
	SetSubclaim = 1,
	ContestAction = 2,
	RosterAction = 3
}

/// <summary>
/// Request/response RPC for Claim Motherboard UI mutations so remote multiplayer clients receive
/// server-authoritative acceptance and error feedback directly in the terminal status banner.
/// </summary>
public sealed class ClaimMutationRpc : INetworkRPC {
	public long BoardId { get; set; }
	public byte Kind { get; set; }
	public byte SubAction { get; set; }
	public bool Flag { get; set; }
	public int IntArg { get; set; }
	public long LongArg { get; set; }
	public ulong UlongArg { get; set; }
	public string TextA { get; set; } = string.Empty;
	public string TextB { get; set; } = string.Empty;

	internal ClaimActionOutcome Outcome { get; private set; }

	/// <inheritdoc />
	public void SerializeCall(RocketBinaryWriter writer) {
		writer.WriteInt64(BoardId);
		writer.WriteByte(Kind);
		writer.WriteByte(SubAction);
		writer.WriteBoolean(Flag);
		writer.WriteInt32(IntArg);
		writer.WriteInt64(LongArg);
		writer.WriteUInt64(UlongArg);
		writer.WriteString(TextA ?? string.Empty);
		writer.WriteString(TextB ?? string.Empty);
	}

	/// <inheritdoc />
	public void DeserializeCall(RocketBinaryReader reader) {
		BoardId = reader.ReadInt64();
		Kind = reader.ReadByte();
		SubAction = reader.ReadByte();
		Flag = reader.ReadBoolean();
		IntArg = reader.ReadInt32();
		LongArg = reader.ReadInt64();
		UlongArg = reader.ReadUInt64();
		TextA = reader.ReadString() ?? string.Empty;
		TextB = reader.ReadString() ?? string.Empty;
	}

	/// <inheritdoc />
	public UniTask ProcessCall(long clientId) {
		Outcome = ClaimActionOutcome.Fail("UNAVAILABLE");
		if (!NetworkRoles.IsAuthoritative || !ThingLifetime.TryFindAlive(BoardId, out ClaimMotherboard board)) {
			return UniTask.CompletedTask;
		}
		Outcome = ExecuteOnServer(clientId, board);
		return UniTask.CompletedTask;
	}

	/// <inheritdoc />
	public void SerializeResult(RocketBinaryWriter writer) {
		writer.WriteBoolean(Outcome.Accepted);
		writer.WriteBoolean(Outcome.IsWarning);
		writer.WriteString(Outcome.Message ?? string.Empty);
	}

	/// <inheritdoc />
	public void DeserializeResult(RocketBinaryReader reader) {
		bool accepted = reader.ReadBoolean();
		bool isWarning = reader.ReadBoolean();
		string msg = reader.ReadString() ?? string.Empty;
		Outcome = new ClaimActionOutcome(accepted, msg, isWarning);
	}

	private ClaimActionOutcome ExecuteOnServer(long clientId, ClaimMotherboard board) => (ClaimMutationKind)Kind switch {
		ClaimMutationKind.SetConfig => AreaClaimNetwork.ExecuteSetConfigServer(clientId, board, IntArg, TextA),
		ClaimMutationKind.SetSubclaim => AreaClaimNetwork.ExecuteSetSubclaimServer(clientId, board, LongArg, Flag, TextA, TextB, IntArg, SubAction != 0),
		ClaimMutationKind.ContestAction => AreaClaimNetwork.ExecuteContestRpcServer(clientId, board, (ClaimContestAction)SubAction, IntArg),
		ClaimMutationKind.RosterAction => ClaimRosterNetwork.ExecuteRosterActionServer(clientId, board, (ClaimRosterAction)SubAction, Flag, UlongArg),
		_ => ClaimActionOutcome.Fail("INVALID REQUEST")
	};
}

/// <summary>Session-scoped async dispatcher for <see cref="ClaimMutationRpc"/> calls.</summary>
internal static class ClaimMutationDispatch {
	private static readonly RpcSessionScope SessionScope = new();

	/// <summary>Invalidates any in-flight client RPC callbacks across world unloads.</summary>
	public static void Reset() => SessionScope.Invalidate();

	/// <summary>Sends <paramref name="rpc"/> to the host and invokes <paramref name="onOutcome"/> if still in the same session.</summary>
	public static void SendToHost(ClaimMutationRpc rpc, Action<ClaimActionOutcome> onOutcome) {
		if (rpc == null || !NetworkRoles.IsRemoteClient) {
			return;
		}
		InvokeAsync(rpc, onOutcome, SessionScope.CurrentGeneration).Forget();
	}

	private static async UniTaskVoid InvokeAsync(ClaimMutationRpc rpc, Action<ClaimActionOutcome> onOutcome, int generation) {
		try {
			await rpc.CallHost();
		} catch (Exception) {
			return;
		}
		if (!SessionScope.IsCurrent(generation) || GameManager.IsBatchMode || NetworkManager.IsServer) {
			return;
		}
		onOutcome?.Invoke(rpc.Outcome);
	}
}
