<template>
  <div id="app" class="min-h-screen flex flex-col">

    <AppHeader />

    <main id="main" tabindex="-1" class="flex-grow outline-none">
      <router-view/>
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


