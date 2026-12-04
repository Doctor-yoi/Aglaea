import { createRouter, createWebHistory } from 'vue-router'

import { hasSession } from '@/services/session'
import { usePermissionCheck } from '@/navigation'
import { getSafeRedirect, useAuthStore } from '@/stores/auth'
import { useOrgStore } from '@/stores/org'
import { usePluginStore } from '@/stores/plugins'

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    {
      path: '/',
      name: 'console',
      component: () => import('@/layouts/ConsoleLayout.vue'),
      children: [
        {
          path: '',
          name: 'home',
          component: () => import('@/views/HomeView.vue'),
          meta: { title: '概览', requiresAuth: true },
        },
        {
          path: 'org',
          name: 'org',
          component: () => import('@/views/org/OrgView.vue'),
          meta: {
            title: '组织架构',
            requiresAuth: true,
            permission: ['org.manage', 'enrollment.manage', 'clients.read', 'roles.assign'],
          },
        },
        {
          path: 'clients',
          name: 'clients',
          component: () => import('@/views/clients/ClientListView.vue'),
          meta: { title: '客户端', requiresAuth: true, permission: 'clients.read' },
        },
        {
          path: 'clients/:id',
          name: 'client-detail',
          component: () => import('@/views/clients/ClientDetailView.vue'),
          meta: { title: '客户端', requiresAuth: true, permission: 'clients.read' },
        },
        {
          path: 'users',
          name: 'users',
          component: () => import('@/views/users/UserListView.vue'),
          meta: { title: '用户', requiresAuth: true, permission: ['users.manage', 'roles.assign'] },
        },
        {
          path: 'roles',
          name: 'roles',
          component: () => import('@/views/roles/RoleListView.vue'),
          meta: { title: '角色', requiresAuth: true, permission: ['roles.manage', 'roles.assign'] },
        },
        {
          path: 'plugins',
          name: 'plugins',
          component: () => import('@/views/plugins/PluginListView.vue'),
          meta: { title: '插件', requiresAuth: true, permission: 'plugins.manage', global: true },
        },
        {
          path: 'operation-logs',
          name: 'operation-logs',
          component: () => import('@/views/operation-logs/OperationLogView.vue'),
          meta: { title: '操作日志', requiresAuth: true, permission: 'logs.read', global: true },
        },
        {
          path: 'settings',
          name: 'settings',
          component: () => import('@/views/settings/SettingsView.vue'),
          meta: { title: '设置', requiresAuth: true },
        },
        {
          path: 'profile',
          name: 'profile',
          component: () => import('@/views/profile/ProfileView.vue'),
          meta: { title: '个人设置', requiresAuth: true },
        },
        {
          path: 'forbidden',
          name: 'forbidden',
          component: () => import('@/views/ForbiddenView.vue'),
          meta: { title: '没有权限', requiresAuth: true },
        },
      ],
    },
    {
      path: '/auth',
      component: () => import('@/layouts/AuthLayout.vue'),
      children: [
        {
          path: '/login',
          name: 'login',
          component: () => import('@/views/auth/LoginView.vue'),
          meta: { title: '登录' },
        },
        {
          path: '/setup',
          name: 'setup',
          component: () => import('@/views/auth/SetupView.vue'),
          meta: { title: '初始化' },
        },
      ],
    },
    {
      path: '/:pathMatch(.*)*',
      name: 'not-found',
      component: () => import('@/views/NotFoundView.vue'),
      meta: { title: '页面不存在' },
    },
  ],
})

router.beforeEach(async (to) => {
  const auth = useAuthStore()

  // 未初始化的服务器只能访问初始化页。服务器不可达时继续导航，由页面显示错误。
  if (auth.initialized !== true) {
    try {
      await auth.checkInitialized()
    } catch {
      // 忽略
    }
  }

  if (auth.initialized === false) {
    return to.name === 'setup' ? true : { name: 'setup', replace: true }
  }

  if (to.name === 'setup') {
    return { name: hasSession() ? 'home' : 'login', replace: true }
  }

  if (to.name === 'login') {
    if (!hasSession()) {
      return true
    }

    try {
      await auth.ensureLoaded()
      return hasSession() ? getSafeRedirect(to.query.redirect) : true
    } catch {
      return true
    }
  }

  // 插件页面在插件前端加载后才注册：加载完成后重新匹配一次。
  if (to.name === 'not-found' && hasSession()) {
    const plugins = usePluginStore()
    if (!plugins.loaded) {
      try {
        await auth.ensureLoaded()
        await plugins.load()
      } catch {
        // 忽略，显示页面不存在。
      }

      if (router.resolve(to.fullPath).name !== 'not-found') {
        return to.fullPath
      }
    }
  }

  if (!to.meta.requiresAuth) {
    return true
  }

  if (!hasSession()) {
    return { name: 'login', query: { redirect: to.fullPath } }
  }

  try {
    await auth.ensureLoaded()
    await useOrgStore().load()
  } catch {
    if (!hasSession()) {
      return { name: 'login', query: { redirect: to.fullPath } }
    }
    // 网络错误时继续导航，页面会显示加载失败。
  }

  if (auth.access && !usePermissionCheck()(to.meta)) {
    return { name: 'forbidden', query: { from: to.fullPath }, replace: true }
  }

  return true
})

router.afterEach((to) => {
  document.title = to.meta.title ? `${to.meta.title} - Aglaea 集控` : 'Aglaea 集控'
})

export default router
