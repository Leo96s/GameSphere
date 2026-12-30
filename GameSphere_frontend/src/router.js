import { createRouter, createWebHistory } from 'vue-router';
import AppFooter from '@/layout/AppFooter.vue';
import AppHeader from '@/layout/AppHeader.vue';
import Landing from '@/views/Landing/LandingPage.vue';
import Login from '@/views/Login/LoginPage.vue';
import RequestCodePage from '@/views/Login/RequestCodePage.vue';
import UseCodePage from '@/views/Login/UseCodePage.vue';
import PrivacyPage from '@/views/Privacy/PrivacyPage.vue';
import RegisterPage from '@/views/Register/RegisterPage.vue';
import Profile from '@/views/Profile/ProfilePage.vue';
import SteamImportPage from '@/features/library/SteamImportPage.vue';
import SteamLinkPage from '@/views/Profile/SteamLinkPage.vue';
import PcLinkPage from '@/views/Profile/PcLinkPage.vue';
import ContactPage from '@/features/contact/ContactPage.vue';
import AddGamePage from '@/features/library/AddGamePage.vue';
import GamePage from '@/features/library/GamePage.vue';
import LibraryPage from '@/features/library/LibraryPage.vue';
import MedalsPage from '@/features/medals/MedalsPage.vue';
import UnreadSavesPage from '@/features/admin/UnreadSavesPage.vue';
import { getCurrentRole, getCurrentUser } from '@/services/authService';

const getToken = () => getCurrentUser();

export const createNavigationGuard = ({
  getToken: readToken = getToken,
  getCurrentRole: readCurrentRole = getCurrentRole,
} = {}) => (to) => {
  if (!to.meta.requiresAuth && !to.meta.requiresAdmin) {
    return true;
  }

  if (!readToken()) {
    return { name: 'landing' };
  }

  if (to.meta.requiresAdmin && readCurrentRole() !== 'Admin') {
    return { name: 'landing' };
  }

  return true;
};

export const routes = [
  {
    path: '/',
    name: 'landing',
    components: {
      header: AppHeader,
      default: Landing,
      footer: AppFooter,
    },
  },
  {
    path: '/login',
    name: 'login',
    components: {
      header: AppHeader,
      default: Login,
      footer: AppFooter,
    },
  },
  {
    path: '/register',
    name: 'register',
    components: {
      header: AppHeader,
      default: RegisterPage,
      footer: AppFooter,
    },
  },
  {
    path: '/privacy',
    name: 'privacy',
    component: PrivacyPage,
  },
  {
    path: '/admin/unread-saves',
    name: 'unreadSaves',
    component: UnreadSavesPage,
    meta: { requiresAuth: true, requiresAdmin: true },
  },
  {
    path: '/library',
    name: 'library',
    component: LibraryPage,
    meta: { requiresAuth: true },
  },
  {
    path: '/library/add',
    name: 'addGame',
    component: AddGamePage,
    meta: { requiresAuth: true },
  },
  {
    path: '/library/import',
    name: 'importGames',
    component: SteamImportPage,
    meta: { requiresAuth: true },
  },
  {
    path: '/library/:id(\\d+)',
    name: 'game',
    component: GamePage,
    props: (route) => ({ id: Number(route.params.id) }),
    meta: { requiresAuth: true },
  },
  {
    path: '/contact',
    name: 'contact',
    component: ContactPage,
    meta: { requiresAuth: true },
  },
  {
    path: '/medals',
    name: 'medals',
    component: MedalsPage,
    meta: { requiresAuth: true },
  },
  {
    path: '/profile',
    name: 'profile',
    components: {
      header: AppHeader,
      default: Profile,
      footer: AppFooter,
    },
    meta: { requiresAuth: true },
  },
  {
    path: '/profile/steam',
    name: 'steamLink',
    component: SteamLinkPage,
    meta: { requiresAuth: true },
  },
  {
    // No requiresAuth: without a session the page keeps the code and asks to sign in.
    path: '/profile/pc',
    name: 'pcLink',
    component: PcLinkPage,
  },
  {
    path: '/forgetPassword/sentCode',
    name: 'sentCode',
    components: {
      header: AppHeader,
      default: RequestCodePage,
      footer: AppFooter,
    },
    props: { default: { kind: 'password' } },
  },
  {
    path: '/forgetPassword/resetPassword',
    name: 'resetPassword',
    components: {
      header: AppHeader,
      default: UseCodePage,
      footer: AppFooter,
    },
    props: { default: { kind: 'password' } },
  },
  {
    path: '/recoverAccount/sentCode',
    name: 'accountRecoverySentCode',
    components: {
      header: AppHeader,
      default: RequestCodePage,
      footer: AppFooter,
    },
    props: { default: { kind: 'account' } },
  },
  {
    path: '/recoverAccount/recover',
    name: 'accountRecover',
    components: {
      header: AppHeader,
      default: UseCodePage,
      footer: AppFooter,
    },
    props: { default: { kind: 'account' } },
  },
];

const router = createRouter({
  history: createWebHistory(),
  routes,
  linkExactActiveClass: 'active',
  scrollBehavior: (to) => {
    if (to.hash) {
      return { selector: to.hash };
    }

    return { x: 0, y: 0 };
  },
});

router.beforeEach(createNavigationGuard());

export default router;
