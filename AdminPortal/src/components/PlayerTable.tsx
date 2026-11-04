import { Link } from "react-router-dom";
import type { AdminEnvironment } from "../app/AdminEnvironmentContext";
import type { PlayerListItem } from "../types/api";
import { DataEnvironmentBadge } from "./DataEnvironmentBadge";
import { Time } from "./Time";
import { formatLanguage } from "../types/language";
import { formatLinkedProviders } from "../types/loginProvider";

export function PlayerTable({ players, environment }: { players: PlayerListItem[]; environment: AdminEnvironment }) {
  if (!players.length) return <div className="empty-state">표시할 유저가 없습니다.</div>;
  return (
    <div className="table-wrap">
      <table>
        <thead><tr><th>유저</th><th>언어</th><th>데이터 서버</th><th>상태</th><th>계정 연동</th><th>플랫폼</th><th>버전</th><th>최근 접속</th><th>우편</th></tr></thead>
        <tbody>
          {players.map((player) => (
            <tr key={player.playerId}>
              <td>
                <Link className="primary-link" to={`/${environment}/users/${player.playerId}`}>{player.displayName || "Player"}</Link>
                <span className="mono subline">{player.playerId}</span>
              </td>
              <td>{formatLanguage(player.languageCode)}</td>
              <td><DataEnvironmentBadge environment={environment} /></td>
              <td><span className="dot dot-ok" />{player.accountStatus}</td>
              <td>{formatLinkedProviders(player.linkedProviders)}</td>
              <td>{player.lastLoginPlatform ?? "—"}</td>
              <td>{player.lastClientVersion ?? "—"} <span className="muted">({player.lastClientBuild ?? 0})</span></td>
              <td><Time value={player.lastLoginAt} /></td>
              <td><Link className="text-link" to={`/${environment}/mails?playerId=${encodeURIComponent(player.playerId)}`}>발송</Link></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
