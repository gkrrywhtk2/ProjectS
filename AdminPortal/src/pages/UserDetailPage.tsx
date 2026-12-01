import { accountStatusLabel } from "../components/PlayerTable";
import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, useParams } from "react-router-dom";
import { useAdminEnvironment } from "../app/AdminEnvironmentContext";
import { adminApi } from "../api/queries";
import { useRuntimeConfig } from "../app/runtimeConfig";
import { useAuth } from "../auth/AuthContext";
import { ErrorState, LoadingState } from "../components/AsyncState";
import { DataEnvironmentBadge } from "../components/DataEnvironmentBadge";
import { DailyLoginCard } from "../components/DailyLoginCard";
import { JsonSummary } from "../components/JsonSummary";
import { PlayerDataCard } from "../components/PlayerDataCard";
import { Time } from "../components/Time";
import { formatLanguage } from "../types/language";
import { formatLinkedProviders } from "../types/loginProvider";

export function UserDetailPage() {
  const config = useRuntimeConfig();
  const { environment, mailReadOnly: readOnly } = useAdminEnvironment();
  const { playerId = "" } = useParams();
  const { session } = useAuth();
  const [runeCursor, setRuneCursor] = useState<string | null>(null);
  const [runeHistory, setRuneHistory] = useState<(string | null)[]>([]);
  const [purchaseCursor, setPurchaseCursor] = useState<string | null>(null);
  const [purchaseHistory, setPurchaseHistory] = useState<(string | null)[]>([]);
  useEffect(() => {
    setRuneCursor(null);
    setRuneHistory([]);
    setPurchaseCursor(null);
    setPurchaseHistory([]);
  }, [environment, playerId]);
  const detail = useQuery({
    queryKey: ["environment", environment, "player", playerId],
    queryFn: () => adminApi.player(config, environment, playerId),
  });
  const runes = useQuery({
    queryKey: ["environment", environment, "runes", playerId, runeCursor],
    queryFn: () => adminApi.runes(config, environment, playerId, runeCursor),
    enabled: Boolean(detail.data),
  });
  const canViewPurchases = environment === "live" && (session?.role === "operator" || session?.role === "admin");
  const purchases = useQuery({
    queryKey: ["environment", environment, "google-purchases", playerId, purchaseCursor],
    queryFn: () => adminApi.googlePurchases(config, environment, playerId, purchaseCursor),
    enabled: Boolean(detail.data) && canViewPurchases,
  });
  if (detail.isLoading) return <LoadingState />;
  if (!detail.data) return <ErrorState error={detail.error} retry={() => void detail.refetch()} />;
  const { player, economy, dataEnvironment, editableData } = detail.data;
  const editableCard = (title: string, section: "profile" | "progression" | "wallet" | "resources" | "heroes" | "skills" | "stages" | "box", value: unknown) =>
    <PlayerDataCard key={`${environment}:${playerId}:${section}`} title={title} value={value}
      playerId={playerId} section={section} editable={player.accountStatus === "ACTIVE" ? editableData?.[section] : undefined} />;
  return <div className="page">
    <div className="breadcrumb"><Link to={`/${environment}/users`}>유저</Link><span>/</span><span className="mono">{player.playerId}</span></div>
    <header className="page-header"><div><span className="eyebrow">{environment.toUpperCase()} PLAYER DETAIL</span><h1>{player.displayName}</h1><p className="mono">{player.playerId}</p><DataEnvironmentBadge environment={dataEnvironment} /></div><div className="mail-user-actions"><span className="count-pill">{accountStatusLabel(player.accountStatus)}</span>{!readOnly && player.accountStatus === "ACTIVE" && <Link className="button primary" to={`/${environment}/mails?playerId=${encodeURIComponent(player.playerId)}`}>이 유저에게 우편</Link>}</div></header>
    {player.accountStatus === "ACTIVE" && <DailyLoginCard key={`${environment}:${playerId}`} playerId={playerId} status={detail.data.dailyLogin} onRefresh={() => { void detail.refetch(); }} />}
    <section className="detail-grid">
      <article className="panel"><h2>Profile</h2><dl className="key-values"><dt>데이터 서버</dt><dd><DataEnvironmentBadge environment={dataEnvironment} /></dd>{player.withdrawalRequestedAt && <><dt>탈퇴 신청</dt><dd><Time value={player.withdrawalRequestedAt} timeZone="Asia/Seoul" /> KST</dd></>}
      {player.deletionDueAt && <><dt>삭제 예정</dt><dd><Time value={player.deletionDueAt} timeZone="Asia/Seoul" /> KST</dd></>}
      {player.withdrawalCancelledAt && <><dt>탈퇴 철회</dt><dd><Time value={player.withdrawalCancelledAt} timeZone="Asia/Seoul" /> KST</dd></>}
      <dt>계정 연동</dt><dd>{formatLinkedProviders(player.linkedProviders)}</dd><dt>언어</dt><dd>{formatLanguage(player.languageCode)}</dd><dt>Storage</dt><dd>{player.storageMode}</dd><dt>Baseline</dt><dd>v{player.newPlayerBaselineVersion}</dd><dt>생성</dt><dd><Time value={player.createdAt} /></dd><dt>첫 접속</dt><dd>{player.firstLogin.platform} · <Time value={player.firstLogin.at} /></dd><dt>마지막 접속</dt><dd>{player.lastLogin.platform} · {player.lastLogin.clientVersion} ({player.lastLogin.clientBuild})<br /><Time value={player.lastLogin.at} /></dd><dt>클라이언트 보고 환경</dt><dd>{player.lastLogin.environment ?? "정보 없음"}</dd><dt>기기 모델</dt><dd>{player.lastLogin.deviceModel}</dd><dt>접속 지역</dt><dd>{formatRegion(player.lastLogin.region)}</dd></dl><p className="muted">클라이언트 보고 환경, 기기 모델, 지역은 접속 시 클라이언트가 보낸 참고 정보입니다.</p></article>
      {editableData?.profile && editableCard("Profile Data", "profile", editableData.profile.value)}
      {editableData?.progression && editableCard("Player Progression", "progression", editableData.progression.value)}
      {editableCard("Wallet", "wallet", economy.wallet)}
      {editableCard("Resource State", "resources", economy.resources)}
      {editableCard("Hero Summary", "heroes", economy.heroes)}
      {editableCard("Skill Summary", "skills", economy.skills)}
      {editableCard("Stage Summary", "stages", economy.stages)}
      {editableCard("Box State", "box", economy.box)}
      <EconomyCard title="Rune Summary" value={economy.runeSummary} />
      <EconomyCard title="Active Run" value={economy.activeStageRun} />
    </section>
    <section className="panel"><div className="section-header"><div><span className="eyebrow">PAGINATED</span><h2>Rune instances</h2></div></div>
      {runes.isLoading ? <LoadingState /> : runes.error || !runes.data ? <ErrorState error={runes.error} retry={() => void runes.refetch()} /> : <><div className="table-wrap"><table><thead><tr><th>Owned Rune ID</th><th>Definition</th><th>Location</th><th>장착</th></tr></thead><tbody>{runes.data.items.map((rune) => <tr key={rune.ownedRuneId}><td className="mono">{rune.ownedRuneId}</td><td>{rune.runeDefinitionId}</td><td>{rune.location}</td><td>{rune.equippedHeroId ? `${rune.equippedHeroId} / ${rune.equippedSlotIndex}` : "—"}</td></tr>)}</tbody></table></div><div className="pagination"><button className="button secondary" disabled={!runeHistory.length} type="button" onClick={() => { const previous = [...runeHistory]; setRuneCursor(previous.pop() ?? null); setRuneHistory(previous); }}>이전</button><button className="button secondary" disabled={!runes.data.nextCursor} type="button" onClick={() => { setRuneHistory((items) => [...items, runeCursor]); setRuneCursor(runes.data.nextCursor); }}>다음</button></div></>}
    </section>
    {canViewPurchases && <section className="panel"><div className="section-header"><h2>Google Play 구매 내역</h2></div>
      {purchases.isLoading ? <LoadingState /> : purchases.error || !purchases.data
        ? <ErrorState error={purchases.error} retry={() => void purchases.refetch()} />
        : <><div className="table-wrap"><table><thead><tr><th>구매 시각</th><th>주문 번호</th><th>앱 패키지</th><th>상품</th><th>젬</th><th>구매 상태</th><th>소비 상태</th><th>결제 구분</th></tr></thead><tbody>
          {purchases.data.items.map((purchase, index) => <tr key={`${purchase.orderId ?? ""}-${purchase.grantedAt}-${index}`}>
            <td><Time value={purchase.grantedAt} /></td><td className="mono">{purchase.orderId ?? "—"}</td><td className="mono">{purchase.packageName ?? "미확인"}</td>
            <td>{purchase.productId}</td><td>{purchase.gems}</td>
            <td>{purchase.status === "REVOKED" ? "환불·취소" : "지급"}</td>
            <td>{purchase.consumeStatus === "CONSUMED" ? "완료" : purchase.consumeStatus === "CANCELLED" ? "취소" : "대기"}</td>
            <td>{purchase.testPurchase ? "테스트" : "일반"}</td>
          </tr>)}
        </tbody></table></div>{purchases.data.items.length === 0 && <p className="muted">구매 내역이 없습니다.</p>}
        <div className="pagination"><button className="button secondary" type="button" disabled={!purchaseHistory.length} onClick={() => { const previous = [...purchaseHistory]; setPurchaseCursor(previous.pop() ?? null); setPurchaseHistory(previous); }}>이전</button>
          <button className="button secondary" type="button" disabled={!purchases.data.nextCursor} onClick={() => { setPurchaseHistory((items) => [...items, purchaseCursor]); setPurchaseCursor(purchases.data!.nextCursor); }}>다음</button></div></>}
    </section>}
  </div>;
}

function formatRegion(region: string) {
  if (region === "Unknown") return region;
  try {
    const name = new Intl.DisplayNames(["ko"], { type: "region" }).of(region);
    return name ? `${name} (${region})` : region;
  } catch {
    return region;
  }
}

function EconomyCard({ title, value }: { title: string; value: unknown }) {
  return <article className="panel"><h2>{title}</h2><JsonSummary value={value} /></article>;
}
