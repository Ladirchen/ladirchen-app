import { createPinia } from "pinia";
import { createSSRApp } from "vue";
import { renderToString } from "vue/server-renderer";
import { createI18n } from "vue-i18n";
import { createMemoryHistory, createRouter } from "vue-router";
import { describe, expect, it } from "vite-plus/test";
import { createEmptyFamilyWorldInitialData } from "@/infrastructure/empty-family-world-initial-data";
import en from "@/locales/en.json";
import { createFamilyWorldStoreDefinition, FAMILY_WORLD_STORE_DEFINITION } from "@/stores/family-world";
import FamilyWorldNavigation from "./FamilyWorldNavigation.vue";

async function renderNavigation(role: "child" | "guardian") {
  const pinia = createPinia();
  const useStore = createFamilyWorldStoreDefinition({ create: createEmptyFamilyWorldInitialData });
  const store = useStore(pinia);
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: "/:pathMatch(.*)*", component: { render: () => null } }],
  });
  const app = createSSRApp(FamilyWorldNavigation);
  app.use(pinia);
  app.use(createI18n({ legacy: false, locale: "en", messages: { en } as never }));
  app.use(router);
  app.provide(FAMILY_WORLD_STORE_DEFINITION, useStore);
  store.viewerRole = role;
  await router.push("/app");
  await router.isReady();

  return renderToString(app);
}

describe("family world navigation", () => {
  it("hides the family menu from children", async () => {
    const html = await renderNavigation("child");

    expect(html).not.toContain('href="/app/family"');
  });

  it("shows the family menu to adults", async () => {
    const html = await renderNavigation("guardian");

    expect(html).toContain('href="/app/family"');
  });
});
