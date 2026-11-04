import type { LinkedProviders } from "./api";

const providerLabels = {
  apple: "Apple 연동",
  google: "Google 연동",
};

export function formatLinkedProviders(providers: LinkedProviders) {
  if (!providers) return "확인 불가";
  if (!providers.length) return "게스트";
  return providers.map((provider) => providerLabels[provider]).join(" · ");
}
