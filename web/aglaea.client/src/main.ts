import './styles/main.css'

import App from './App.vue'
import router from './router'
import { onSessionEnd } from './services/session'

const app = createApp(App)

app.use(createPinia())
app.use(router)

// 会话结束（退出登录、刷新令牌失效、其它标签页退出）时回到登录页。
onSessionEnd((reason) => {
  const current = router.currentRoute.value
  if (current.meta.requiresAuth) {
    void router.replace({
      name: 'login',
      query: reason === 'expired' ? { redirect: current.fullPath } : {},
    })
  }
})

app.mount('#app')
