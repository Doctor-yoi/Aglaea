import './styles/main.css'

import App from './App.vue'
import router from './router'
import { installPluginHost } from './plugin-host/host'
import { onSessionEnd } from './services/session'
import { useOrgStore } from './stores/org'
import { useRealtimeStore } from './stores/realtime'

const app = createApp(App)

app.use(createPinia())
installPluginHost()
app.use(router)

// 会话结束（退出登录、刷新令牌失效、其它标签页退出）时回到登录页。
onSessionEnd((reason) => {
  void useRealtimeStore().stop()
  useOrgStore().reset()
  const current = router.currentRoute.value
  if (current.meta.requiresAuth) {
    void router.replace({
      name: 'login',
      query: reason === 'expired' ? { redirect: current.fullPath } : {},
    })
  }
})

app.mount('#app')
