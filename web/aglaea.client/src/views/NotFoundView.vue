<template>
  <div class="flex h-full items-center justify-center">
    <n-result status="404" title="页面不存在" description="你要找的页面不在这里。">
      <template #footer>
        <n-button @click="$router.push('/')">返回首页</n-button>
      </template>
    </n-result>
  </div>
</template>
