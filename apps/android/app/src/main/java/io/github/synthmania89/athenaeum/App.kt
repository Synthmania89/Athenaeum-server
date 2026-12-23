package io.github.synthmania89.athenaeum

import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager

class App : Application() {
    override fun onCreate() {
        super.onCreate()
        val channel = NotificationChannel(PlaybackService.CHANNEL, getString(R.string.playback), NotificationManager.IMPORTANCE_LOW)
        channel.description = getString(R.string.playback_channel)
        channel.setShowBadge(false)
        getSystemService(NotificationManager::class.java).createNotificationChannel(channel)
    }
}
