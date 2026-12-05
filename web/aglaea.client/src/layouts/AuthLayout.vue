<script setup lang="ts">
import brandLogo from '@/assets/classisland.svg'
</script>

<template>
  <div class="flex min-h-full items-center justify-center px-6 py-16">
    <div class="w-full max-w-[360px]">
      <img :src="brandLogo" alt="Aglaea" class="mb-8 size-10">
      <router-view />
    </div>
  </div>
</template>
