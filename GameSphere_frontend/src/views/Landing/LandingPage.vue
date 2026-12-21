<template>
  <div class="landing-page">

    <!-- Hero Section -->
    <section class="hero-section text-center py-24 bg-background">
      <div class="container mx-auto px-4">
        <h1 class="text-5xl font-bold mb-4 text-foreground">Your games. Your saves. Your progress.</h1>
        <p class="text-xl text-muted-foreground mb-8">One place for the games you play and what you achieve in them.</p>
        <Button asChild>
          <router-link to="/register" class="px-8 py-3 text-lg">
            Get Started
          </router-link>
        </Button>
      </div>
    </section>

    <!-- Features Section -->
    <section class="features-section py-24">
      <div class="container mx-auto px-4 text-center">
        <h2 class="text-4xl font-semibold mb-12">What we are building</h2>
        <div class="grid grid-cols-1 md:grid-cols-3 gap-8">

          <!-- Feature 1 -->
          <div class="feature-box p-6 border rounded-lg hover:shadow-lg transition">
            <BookOpenIcon class="w-16 h-16 text-primary mx-auto mb-4"/>
            <h4 class="text-xl font-bold mb-2">Game library</h4>
            <p class="text-muted-foreground">Keep your saves and hours played together, for every game.</p>
          </div>

          <!-- Feature 2 -->
          <div class="feature-box p-6 border rounded-lg hover:shadow-lg transition">
            <TrophyIcon class="w-16 h-16 text-primary mx-auto mb-4"/>
            <h4 class="text-xl font-bold mb-2">Achievements</h4>
            <p class="text-muted-foreground">Challenges for each game, with progress read from your save.</p>
          </div>

          <!-- Feature 3 -->
          <div class="feature-box p-6 border rounded-lg hover:shadow-lg transition">
            <SparklesIcon class="w-16 h-16 text-primary mx-auto mb-4"/>
            <h4 class="text-xl font-bold mb-2">Levels and medals</h4>
            <p class="text-muted-foreground">Earn XP and level up as you complete challenges.</p>
          </div>

        </div>
      </div>
    </section>

    <!-- Call to Action Section -->
    <section class="cta-section bg-primary text-white py-24 text-center">
      <div class="container mx-auto px-4">
        <h2 class="text-4xl font-bold mb-4">Ready to start?</h2>
        <p class="text-xl mb-8">Create your account and set up your profile.</p>
        <Button asChild variant="default">
          <router-link to="/register" class="px-8 py-3 text-lg">
            Sign Up Now
          </router-link>
        </Button>
      </div>
    </section>

  </div>
</template>

<script setup>
/**
 * LandingPage View
 * * The main entry point of the application. This component features
 * a Hero section, a Features grid highlighting core services (library, achievements, levels),
 * and a Call to Action (CTA) to encourage user registration.
 * * @component
 */

import { Button } from "@/components/ui/button";
/**
 * Icons imported from Heroicons (Vue 24 Outline set).
 * @see {@link https://heroicons.com/}
 */
import { BookOpenIcon, TrophyIcon, SparklesIcon } from '@heroicons/vue/24/outline';
</script>

<style scoped>
.feature-box {
  transition: all 0.3s ease;
}
</style>
