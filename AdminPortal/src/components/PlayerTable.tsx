import { Link } from "react-router-dom";
import { useAdminEnvironment, type AdminEnvironment } from "../app/AdminEnvironmentContext";
import type { PlayerListItem } from "../types/api";
import { DataEnvironmentBadge } from "./DataEnvironmentBadge";
import { Time } from "./Time";
import { formatLanguage } from "../types/language";
import { formatLinkedProviders } from "../types/loginProvider";

export function accountStatusLabel(status: string) {
  if (status === "PENDING_DELETION") return "탈퇴 유예 중";
  if (status === "DELETING") return "삭제 처리 중";
  return status;
}

export function PlayerTable({ players, environment }: { players: PlayerListItem[]; environment: AdminEnvironment }) {
  const { mailReadOnly: readOnly } = useAdminEnvironment();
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
              <td>{player.accountStatus === "ACTIVE" && <span className="dot dot-ok" />}{accountStatusLabel(player.accountStatus)}
                {player.deletionDueAt && <span className="subline"><Time value={player.deletionDueAt} timeZone="Asia/Seoul" /> KST</span>}</td>
              <td>{formatLinkedProviders(player.linkedProviders)}</td>
              <td>{player.lastLoginPlatform ?? "—"}</td>
              <td>{player.lastClientVersion ?? "—"} <span className="muted">({player.lastClientBuild ?? 0})</span></td>
              <td><Time value={player.lastLoginAt} /></td>
              <td>{!readOnly && player.accountStatus === "ACTIVE" && <Link className="text-link" to={`/${environment}/mails?playerId=${encodeURIComponent(player.playerId)}`}>발송</Link>}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
