import groovy.json.JsonSlurper
import java.util.Properties

plugins {
    alias(libs.plugins.android)
    alias(libs.plugins.compose)
    alias(libs.plugins.serialization)
}

// Der Signaturschlüssel liegt außerhalb des Repositorys, siehe README.
// Ohne ihn entsteht wie bisher eine unsignierte Release-Datei.
val signatur = Properties().apply {
    val datei = file(
        providers.gradleProperty("baudorf.signatur").orNull
            ?: "${System.getProperty("user.home")}/Baudorf-App-Schluessel/keystore.properties"
    )
    if (datei.exists()) datei.reader(Charsets.UTF_8).use { load(it) }
}

// Firebase für Benachrichtigungen: google-services.json liegt nur lokal, siehe README.
// Ohne die Datei baut die App normal, der Bereich "Benachrichtigungen" fehlt dann.
val firebase: Map<String, String> = file("google-services.json").takeIf { it.exists() }?.let { datei ->
    val json = JsonSlurper().parse(datei) as Map<*, *>
    val projekt = json["project_info"] as Map<*, *>
    val eintrag = (json["client"] as List<*>).first() as Map<*, *>
    mapOf(
        "FCM_APP" to (eintrag["client_info"] as Map<*, *>)["mobilesdk_app_id"].toString(),
        "FCM_KEY" to ((eintrag["api_key"] as List<*>).first() as Map<*, *>)["current_key"].toString(),
        "FCM_PROJEKT" to projekt["project_id"].toString(),
        "FCM_SENDER" to projekt["project_number"].toString(),
    )
} ?: listOf("FCM_APP", "FCM_KEY", "FCM_PROJEKT", "FCM_SENDER").associateWith { "" }

android {
    namespace = "de.baudorf.crm"
    compileSdk { version = release(37) { minorApiLevel = 2 } }

    defaultConfig {
        applicationId = "de.baudorf.crm"
        minSdk = 28
        targetSdk = 36
        versionCode = 8
        versionName = "1.6.0"
        firebase.forEach { (name, wert) -> buildConfigField("String", name, "\"$wert\"") }
        // Rücksprung aus dem Browser nach der Anmeldung: de.baudorf.crm:/anmeldung
        manifestPlaceholders["appAuthRedirectScheme"] = "de.baudorf.crm"
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }

    signingConfigs {
        if (!signatur.isEmpty) create("release") {
            storeFile = file(signatur.getProperty("storeFile"))
            storePassword = signatur.getProperty("storePassword")
            keyAlias = signatur.getProperty("keyAlias")
            keyPassword = signatur.getProperty("keyPassword")
        }
    }

    buildTypes {
        debug {
            // Lokale Server über "adb reverse", siehe README
            buildConfigField("String", "AUTH_URL", "\"https://localhost:7210\"")
            buildConfigField("String", "CRM_URL", "\"https://localhost:7300\"")
        }
        release {
            signingConfig = signingConfigs.findByName("release")
            buildConfigField("String", "AUTH_URL", "\"https://auth.baudorf.de\"")
            buildConfigField("String", "CRM_URL", "\"https://crm.baudorf.de\"")
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    androidResources { localeFilters += listOf("de", "en") }
}

dependencies {
    implementation(platform(libs.compose.bom))
    implementation(libs.compose.material3)
    implementation(libs.activity.compose)
    implementation(libs.appcompat)
    implementation(libs.biometric)
    implementation(libs.lifecycle.process)
    implementation(libs.lifecycle.viewmodel)
    implementation(libs.navigation)
    implementation(libs.appauth)
    implementation(libs.okhttp)
    implementation(libs.serialization)
    implementation(libs.camera.camera2)
    implementation(libs.camera.lifecycle)
    implementation(libs.camera.video)
    implementation(libs.camera.compose)
    implementation(libs.work)
    implementation(platform(libs.firebase.bom))
    implementation(libs.firebase.messaging)
}
