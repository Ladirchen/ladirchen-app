<template>
  <header class="family-world-header d-flex align-center justify-space-between">
    <RouterLink
      :aria-label="t('common.familyWorldAria')"
      class="family-world-brand d-flex align-end text-decoration-none"
      to="/app"
    >
      <span class="family-world-logo position-relative flex-shrink-0 overflow-hidden" aria-hidden="true">
        <img alt="" src="/ladirchen-logo.png" />
      </span>
      <span class="family-world-wordmark">{{ t("common.appName") }}</span>
    </RouterLink>
    <div
      class="header-stats d-grid align-center"
      :class="{ 'header-stats--guardian': store.viewerRole === 'guardian' }"
    >
      <button
        v-if="store.viewerRole === 'guardian' && store.signedInMember?.guardianAccess !== 'external'"
        class="header-stat header-guardian-week d-flex align-center cursor-pointer"
        :aria-label="guardianWeekAriaLabel"
        aria-haspopup="dialog"
        :data-ladi-heading="t('shell.week.heading')"
        :data-ladi-tip="guardianWeekTip"
        type="button"
        @click="store.piggyBankOpen = true"
      >
        <span class="header-stat-symbol"><LadirchenCoin animated small /></span>
        <span class="header-guardian-week-copy">
          <small>{{ t("shell.week.label") }}</small>
          <strong>
            {{ t("shell.week.summary", { earned: childrenWeekEarned, completed: childrenWeekCompleted }) }}
          </strong>
          <i>{{ t("shell.week.assets", { assets: childrenFamilyCurrency, balance: headerBalance }) }}</i>
        </span>
      </button>
      <template v-else-if="store.viewerRole === 'child'">
        <button
          class="header-stat header-streak d-flex align-center justify-center cursor-pointer"
          :aria-label="t('shell.streak.aria', { days: store.currentParticipationStreakDays })"
          aria-haspopup="dialog"
          :data-ladi-heading="t('shell.streak.heading')"
          :data-ladi-tip="t('shell.streak.tip', { days: store.currentParticipationStreakDays })"
          type="button"
          @click="streakDialog = true"
        >
          <span class="header-stat-symbol"><AnimatedStreakFlame :size="30" /></span>
          <strong>{{ store.currentParticipationStreakDays }}</strong>
          <span class="header-stat-label">{{ t("shell.streak.days") }}</span>
        </button>
        <button
          class="header-stat header-balance d-flex align-center justify-center cursor-pointer"
          :aria-label="
            t('shell.balance.aria', { name: store.displayNameFor(headerBalanceMemberId), balance: headerBalance })
          "
          aria-haspopup="dialog"
          :data-ladi-heading="t('shell.balance.heading')"
          :data-ladi-tip="t('shell.balance.tip', { balance: headerBalance })"
          type="button"
          @click="store.piggyBankOpen = true"
        >
          <span class="header-stat-symbol"><LadirchenCoin animated small /></span>
          <strong>{{ headerBalance }}</strong>
        </button>
      </template>
    </div>
    <div v-if="currentUserAppearance" ref="accountMenuElement" class="header-account">
      <button
        :aria-expanded="accountMenuOpen"
        :aria-label="t('shell.account.menu', { name: currentUserName })"
        aria-haspopup="menu"
        class="header-account-button"
        type="button"
        @click="accountMenuOpen = !accountMenuOpen"
      >
        <AvatarFigure :appearance="currentUserAppearance" calm :size="42" />
      </button>
      <div v-if="accountMenuOpen" class="header-account-menu" role="menu">
        <div class="header-account-identity d-flex align-center ga-3 pa-3">
          <AvatarFigure :appearance="currentUserAppearance" calm :size="46" />
          <strong class="text-truncate">{{ currentUserName }}</strong>
        </div>
        <div class="header-account-actions">
          <RouterLink class="header-account-action" role="menuitem" to="/app/profile" @click="accountMenuOpen = false">
            <span class="i-mdi:cog-outline" aria-hidden="true"></span>
            <span>{{ t("shell.account.settings") }}</span>
          </RouterLink>
          <button
            class="header-account-action header-account-action--logout"
            role="menuitem"
            type="button"
            @click="signOut"
          >
            <span class="i-mdi:logout-variant" aria-hidden="true"></span>
            <span>{{ t("profile.logout.title") }}</span>
          </button>
        </div>
      </div>
    </div>
  </header>

  <AsyncWeeklyStreakDialog v-if="streakDialog" v-model="streakDialog" />
</template>

<script lang="ts" setup>
import { onClickOutside } from "@vueuse/core";
import { computed, defineAsyncComponent, ref } from "vue";
import { useI18n } from "vue-i18n";
import { resolveFamilyMemberAvatarAppearance } from "@/domain/avatar";
import AnimatedStreakFlame from "@/features/streaks/components/AnimatedStreakFlame.vue";
import AvatarFigure from "@/shared/components/avatar/AvatarFigure.vue";
import LadirchenCoin from "@/shared/components/LadirchenCoin.vue";
import { useFamilyWorldStore } from "@/stores/family-world";

const AsyncWeeklyStreakDialog = defineAsyncComponent(
  () => import("@/features/streaks/components/WeeklyStreakDialog.vue"),
);
const store = useFamilyWorldStore();
const { locale, t } = useI18n();
const streakDialog = ref(false);
const accountMenuElement = ref<HTMLElement>();
const accountMenuOpen = ref(false);
const currentUserName = computed(() => store.displayNameFor(store.signedInMemberId));
const currentUserAppearance = computed(() => {
  const member = store.signedInMember;

  return member ? resolveFamilyMemberAvatarAppearance(member, store.members) : undefined;
});
const headerBalanceMemberId = computed(() =>
  store.viewerRole === "guardian" ? store.signedInMemberId : store.activeChildId,
);
const headerBalance = computed(() =>
  store.viewerRole === "guardian" ? store.balanceFor(store.signedInMemberId) : store.availableBalance,
);
const childMembers = computed(() => store.members.filter((member) => member.role === "child"));
const childrenWeekEarned = computed(() =>
  childMembers.value.reduce((sum, child) => sum + store.currentWeekEarnedFor(child.id), 0),
);
const childrenWeekCompleted = computed(() =>
  childMembers.value.reduce((sum, child) => sum + store.currentWeekApprovedContributionCountFor(child.id), 0),
);
const childrenTotalAssets = computed(() =>
  childMembers.value.reduce(
    (sum, child) =>
      sum +
      store.balanceFor(child.id) +
      store.goals.filter((goal) => goal.ownerId === child.id).reduce((goalSum, goal) => goalSum + goal.saved, 0),
    0,
  ),
);
const childrenFamilyCurrency = computed(() =>
  new Intl.NumberFormat(locale.value, {
    style: "currency",
    currency: store.familyCurrencyCode,
    maximumFractionDigits: 2,
  }).format(store.familyCurrencyValue(childrenTotalAssets.value)),
);
const guardianWeekAriaLabel = computed(() =>
  t("shell.week.aria", {
    earned: childrenWeekEarned.value,
    completed: childrenWeekCompleted.value,
    assets: childrenFamilyCurrency.value,
    balance: headerBalance.value,
  }),
);
const guardianWeekTip = computed(() =>
  t("shell.week.tip", { earned: childrenWeekEarned.value, completed: childrenWeekCompleted.value }),
);
onClickOutside(accountMenuElement, () => {
  accountMenuOpen.value = false;
});
async function signOut() {
  accountMenuOpen.value = false;
  await store.signOut();
}
</script>
