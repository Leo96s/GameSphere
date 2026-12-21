<template>
  <div id="app" class="min-h-screen flex flex-col">

    <AppHeader />

    <main id="main" tabindex="-1" class="flex-grow outline-none">
      <!-- Another game is another page, so nothing typed or loaded for the previous one stays. -->
      <router-view :key="String($route.params.id ?? '')" />
    </main>

    <AppFooter />
    <Toaster position="bottom-right" />

  </div>
</template>

<script>
import {defineComponent} from "vue";
import AppHeader from "@/layout/AppHeader.vue";
import AppFooter from "@/layout/AppFooter.vue";
import { Toaster } from "@/components/ui/sonner";
import "vue-sonner/style.css";

export default defineComponent({
  components: {AppFooter, AppHeader, Toaster}
})
</script>

<style scoped>
.fade-enter-active, .fade-leave-active {
  transition: opacity 0.5s;
}
.fade-enter, .fade-leave-to {
  opacity: 0;
}
</style>


