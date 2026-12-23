package io.github.synthmania89.athenaeum

import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager

class App : Application() {
    override fun onCreate() {
        super.onCreate()
        Offline.init(this)
        val channel = NotificationChannel(PlaybackService.CHANNEL, getString(R.string.playback), NotificationManager.IMPORTANCE_LOW)
        channel.description = getString(R.string.playback_channel)
        channel.setShowBadge(false)
        val downloads = NotificationChannel(DownloadService.CHANNEL, getString(R.string.downloads), NotificationManager.IMPORTANCE_LOW)
        downloads.setShowBadge(false)
        getSystemService(NotificationManager::class.java).createNotificationChannels(listOf(channel, downloads))
    }
}
