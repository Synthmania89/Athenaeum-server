import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

// Signing key: apps/android/keystore.properties (never in the repository), or the same four values as environment
// variables on a build server. Without it the release APK is signed with the debug key: fine to try, not to publish.
val signing = Properties().apply {
    val file = rootProject.file("keystore.properties")
    if (file.exists()) file.inputStream().use { load(it) }
    for ((key, env) in mapOf("storeFile" to "ATHENAEUM_KEYSTORE", "storePassword" to "ATHENAEUM_KEYSTORE_PASSWORD", "keyAlias" to "ATHENAEUM_KEY_ALIAS", "keyPassword" to "ATHENAEUM_KEY_PASSWORD"))
        System.getenv(env)?.takeIf { it.isNotEmpty() }?.let { setProperty(key, it) }
}

android {
    namespace = "io.github.synthmania89.athenaeum"
    compileSdk = 36

    defaultConfig {
        applicationId = "io.github.synthmania89.athenaeum"
        minSdk = 26
        targetSdk = 36
        versionCode = 10001
        versionName = "1.0.1"
    }
    signingConfigs {
        if (signing.getProperty("storeFile") != null) create("release") {
            storeFile = rootProject.file(signing.getProperty("storeFile"))
            storePassword = signing.getProperty("storePassword")
            keyAlias = signing.getProperty("keyAlias")
            keyPassword = signing.getProperty("keyPassword")
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
            signingConfig = signingConfigs.findByName("release") ?: signingConfigs.getByName("debug")
        }
    }
    buildFeatures { buildConfig = true }
    // The "which server?" page is shared with the Windows and Linux apps: assets/connect/ comes from apps/shared/connect.
    sourceSets["main"].assets.srcDir("../../shared")
    androidResources { localeFilters += listOf("en", "fr", "es", "it", "pt", "de", "ru", "ja", "ar") }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
    dependenciesInfo { includeInApk = false; includeInBundle = false }
    lint { checkReleaseBuilds = false }
}
kotlin { compilerOptions { jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17) } }

dependencies {
    implementation("androidx.activity:activity-ktx:1.11.0")
    implementation("androidx.core:core-ktx:1.17.0")
    implementation("androidx.core:core-splashscreen:1.0.1")
    implementation("androidx.webkit:webkit:1.14.0")
}
