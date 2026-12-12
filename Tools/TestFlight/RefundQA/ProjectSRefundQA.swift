#if PROJECTS_IOS_REFUND_QA
import Foundation
import StoreKit
import UIKit

// This file is copied into UnityFramework only for the internal refund QA profile.
// It never grants or revokes game currency. Apple makes the refund decision and
// the server must independently verify the resulting signed notification.
public typealias RefundCompletion = @convention(c) (Int32) -> Void

@available(iOS 16.0, *)
@MainActor
private enum RefundQA {
    private struct Candidate {
        let id: UInt64
        let productID: String
        let purchaseDate: Date
    }

    private final class Request {
        let id = UUID()
        let player: UUID
        let completion: RefundCompletion
        var picker: UIAlertController?
        var loadTimeout: Task<Void, Never>?
        var invalidated = false
        var appleSheetIsOpen = false

        init(player: UUID, completion: @escaping RefundCompletion) {
            self.player = player
            self.completion = completion
        }
    }

    private static let officialBundle = "com.komopirates.shootshoothero"
    private static let productNames: [String: String] = [
        "projects.ios.gems.handful": "젬 120개",
        "projects.ios.gems.pouch": "젬 330개",
        "projects.ios.gems.basket": "젬 720개",
        "projects.ios.gems.chest": "젬 1,560개",
        "projects.ios.gems.vault": "젬 4,200개",
        "projects.ios.noads.permanent": "광고 제거"
    ]
    private static var request: Request?

    private static var enabled: Bool {
        Bundle.main.bundleIdentifier == officialBundle &&
        (Bundle.main.object(forInfoDictionaryKey: "ProjectSRefundQAEnabled") as? Bool) == true &&
        (Bundle.main.object(forInfoDictionaryKey: "SKIncludeConsumableInAppPurchaseHistory") as? Bool) == true
    }

    static func open(playerID: String, completion: @escaping RefundCompletion) {
        guard enabled, let player = UUID(uuidString: playerID) else { completion(3); return }
        guard request == nil else { completion(4); return }
        let current = Request(player: player, completion: completion)
        request = current
        // StoreKit's async history enumeration may stall. Never leave game
        // account changes blocked indefinitely while no picker is visible.
        current.loadTimeout = Task { @MainActor in
            do { try await Task.sleep(nanoseconds: 30_000_000_000) }
            catch { return }
            guard self.current(current) else { return }
            finish(current, status: 3)
        }
        Task { @MainActor in await collect(current) }
    }

    static func invalidate() {
        guard let current = request else { return }
        current.invalidated = true
        current.picker?.dismiss(animated: true)
        current.picker = nil
        // A system refund sheet that is already on screen cannot be reliably
        // withdrawn by us. Keep the operation busy until Apple returns.
        if !current.appleSheetIsOpen { finish(current, status: 1) }
    }

    private static func current(_ candidate: Request) -> Bool {
        request?.id == candidate.id && !candidate.invalidated
    }

    private static func finish(_ candidate: Request, status: Int32) {
        guard request?.id == candidate.id else { return }
        request = nil
        candidate.loadTimeout?.cancel()
        candidate.loadTimeout = nil
        candidate.picker = nil
        candidate.completion(status)
    }

    private static func collect(_ currentRequest: Request) async {
        var candidates: [Candidate] = []
        // Bound retained results even when the account has a long purchase history.
        for await result in Transaction.all {
            guard current(currentRequest) else { return }
            guard case .verified(let transaction) = result,
                  transaction.environment == .sandbox,
                  transaction.appBundleID == officialBundle,
                  transaction.appAccountToken == currentRequest.player,
                  transaction.revocationDate == nil,
                  productNames[transaction.productID] != nil else { continue }
            candidates.append(Candidate(id: transaction.id, productID: transaction.productID,
                                        purchaseDate: transaction.purchaseDate))
            if candidates.count > 50 {
                candidates.sort { $0.purchaseDate > $1.purchaseDate }
                candidates.removeLast()
            }
        }
        guard current(currentRequest) else { return }
        currentRequest.loadTimeout?.cancel()
        currentRequest.loadTimeout = nil
        candidates.sort {
            $0.purchaseDate == $1.purchaseDate ? $0.id > $1.id : $0.purchaseDate > $1.purchaseDate
        }
        guard !candidates.isEmpty else { finish(currentRequest, status: 2); return }
        guard let presenter = topViewController() else { finish(currentRequest, status: 3); return }

        let picker = UIAlertController(title: "테스트 환불할 구매 선택",
            message: "현재 게임 계정의 Sandbox 구매만 표시됩니다. 환불 결과는 LIVE 게임 계정에 반영될 수 있습니다.",
            // A modal alert cannot be dismissed by tapping outside its bounds
            // on iPad, which would otherwise bypass our cancel callback.
            preferredStyle: .alert)
        currentRequest.picker = picker
        let dateFormatter = DateFormatter()
        dateFormatter.locale = Locale.current
        dateFormatter.timeZone = TimeZone.current
        dateFormatter.dateFormat = "yyyy.MM.dd HH:mm"
        for candidate in candidates {
            let name = productNames[candidate.productID] ?? candidate.productID
            let suffix = String(candidate.id).suffix(6)
            let label = "\(name) · \(dateFormatter.string(from: candidate.purchaseDate)) · \(suffix)"
            picker.addAction(UIAlertAction(title: label, style: .default) { [weak picker] _ in
                guard let picker = picker else { finish(currentRequest, status: 3); return }
                picker.dismiss(animated: true) {
                    guard current(currentRequest), let scene = foregroundScene() else {
                        finish(currentRequest, status: 3)
                        return
                    }
                    currentRequest.picker = nil
                    currentRequest.appleSheetIsOpen = true
                    Task { @MainActor in
                        // The task may start after the session invalidation was
                        // queued. Recheck immediately before invoking StoreKit.
                        guard current(currentRequest) else {
                            finish(currentRequest, status: 1)
                            return
                        }
                        do {
                            let outcome = try await Transaction.beginRefundRequest(for: candidate.id, in: scene)
                            // Success means that Apple received the request. The refund
                            // and subsequent server adjustment are separate events.
                            if currentRequest.invalidated { finish(currentRequest, status: 1); return }
                            switch outcome {
                            case .success: finish(currentRequest, status: 0)
                            case .userCancelled: finish(currentRequest, status: 1)
                            @unknown default: finish(currentRequest, status: 3)
                            }
                        } catch {
                            finish(currentRequest, status: currentRequest.invalidated ? 1 : 3)
                        }
                    }
                }
            })
        }
        picker.addAction(UIAlertAction(title: "취소", style: .cancel) { _ in
            finish(currentRequest, status: 1)
        })
        presenter.present(picker, animated: true)
    }

    private static func foregroundScene() -> UIWindowScene? {
        UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
            .first { $0.activationState == .foregroundActive && $0.windows.contains(where: \.isKeyWindow) }
    }

    private static func topViewController() -> UIViewController? {
        guard let root = foregroundScene()?.windows.first(where: \.isKeyWindow)?.rootViewController else {
            return nil
        }
        var top = root
        while let presented = top.presentedViewController, !presented.isBeingDismissed { top = presented }
        guard top.viewIfLoaded?.window != nil, !top.isBeingDismissed else { return nil }
        return top
    }

    static func showStatus(_ status: Int32) {
        guard enabled, let presenter = topViewController() else { return }
        let message: String
        switch status {
        case 0: message = "Apple에 테스트 환불 요청을 보냈습니다. 서버 반영은 별도로 확인해 주세요."
        case 1: return
        case 2: message = "현재 게임 계정에서 환불할 수 있는 테스트 구매를 찾지 못했습니다."
        case 3: message = "테스트 환불 화면을 열지 못했습니다. iOS 16 이상 및 테스트 빌드를 확인해 주세요."
        case 4: message = "이미 테스트 환불 요청이 진행 중입니다."
        case 10: message = "게임 계정에 로그인한 뒤 다시 시도해 주세요."
        case 11: message = "현재 계정의 테스트 결제 가능 여부를 확인하지 못했습니다."
        case 12: message = "게임 계정 정보를 확인하지 못했습니다. 다시 접속해 주세요."
        case 13: message = "계정 변경이 끝난 뒤 다시 시도해 주세요."
        default: message = "테스트 환불을 진행하지 못했습니다."
        }
        let alert = UIAlertController(title: "테스트 환불", message: message, preferredStyle: .alert)
        alert.addAction(UIAlertAction(title: "확인", style: .default))
        presenter.present(alert, animated: true)
    }
}

@_cdecl("ProjectSRefundQAOpen")
public func ProjectSRefundQAOpen(_ playerID: UnsafePointer<CChar>?, _ completion: RefundCompletion?) {
    guard let completion = completion else { return }
    let player = playerID.map { String(cString: $0) } ?? ""
    DispatchQueue.main.async {
        guard #available(iOS 16.0, *) else { completion(3); return }
        RefundQA.open(playerID: player, completion: completion)
    }
}

@_cdecl("ProjectSRefundQAInvalidate")
public func ProjectSRefundQAInvalidate() {
    DispatchQueue.main.async {
        guard #available(iOS 16.0, *) else { return }
        RefundQA.invalidate()
    }
}

@_cdecl("ProjectSRefundQAShowStatus")
public func ProjectSRefundQAShowStatus(_ status: Int32) {
    DispatchQueue.main.async {
        if #available(iOS 16.0, *) {
            RefundQA.showStatus(status)
        } else if status == 3,
                  Bundle.main.bundleIdentifier == "com.komopirates.shootshoothero",
                  (Bundle.main.object(forInfoDictionaryKey: "ProjectSRefundQAEnabled") as? Bool) == true,
                  let scene = UIApplication.shared.connectedScenes.compactMap({ $0 as? UIWindowScene })
                      .first(where: { $0.activationState == .foregroundActive }),
                  let presenter = scene.windows.first(where: \.isKeyWindow)?.rootViewController {
            let alert = UIAlertController(title: "테스트 환불",
                message: "테스트 환불은 iOS 16 이상에서 진행할 수 있습니다.", preferredStyle: .alert)
            alert.addAction(UIAlertAction(title: "확인", style: .default))
            presenter.present(alert, animated: true)
        }
    }
}
#endif
