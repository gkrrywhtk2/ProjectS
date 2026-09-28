import { Link } from "react-router-dom";
import type { PlayerListItem } from "../types/api";
import { Time } from "./Time";

export function PlayerTable({ players }: { players: PlayerListItem[] }) {
  if (!players.length) return <div className="empty-state">표시할 유저가 없습니다.</div>;
  return (
    <div className="table-wrap">
      <table>
        <thead><tr><th>유저</th><th>상태</th><th>플랫폼</th><th>버전</th><th>최근 접속</th></tr></thead>
        <tbody>
          {players.map((player) => (
            <tr key={player.playerId}>
              <td>
                <Link className="primary-link" to={`/users/${player.playerId}`}>{player.displayName || "Player"}</Link>
                <span className="mono subline">{player.playerId}</span>
              </td>
              <td><span className="dot dot-ok" />{player.accountStatus}</td>
              <td>{player.lastLoginPlatform ?? "—"} <span className="muted">{player.lastClientEnvironment ?? "—"}</span></td>
              <td>{player.lastClientVersion ?? "—"} <span className="muted">({player.lastClientBuild ?? 0})</span></td>
              <td><Time value={player.lastLoginAt} /></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
