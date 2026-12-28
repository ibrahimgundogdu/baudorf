package de.baudorf.crm.daten

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.AtomicFile
import java.io.File
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/**
 * Bewahrt die Anmeldung und den Schlüssel des Telefons verschlüsselt auf. Der Schlüssel liegt im Android-Schlüsselspeicher und
 * verlässt ihn nie. Die Datei gehört zu den Daten, die Android nicht sichert.
 */
class Tresor(context: Context, name: String = "sitzung") {
    private val datei = AtomicFile(File(context.noBackupFilesDir, name))

    fun lesen(): String? = runCatching {
        val roh = datei.readFully()
        val cipher = Cipher.getInstance(VERFAHREN)
        cipher.init(Cipher.DECRYPT_MODE, schluessel(), GCMParameterSpec(128, roh, 0, IV_LAENGE))
        String(cipher.doFinal(roh, IV_LAENGE, roh.size - IV_LAENGE), Charsets.UTF_8)
    }.getOrNull() // fehlt oder ist nicht mehr lesbar: neu anmelden

    fun schreiben(text: String) {
        val cipher = Cipher.getInstance(VERFAHREN)
        cipher.init(Cipher.ENCRYPT_MODE, schluessel())
        val inhalt = cipher.iv + cipher.doFinal(text.toByteArray(Charsets.UTF_8))
        val strom = datei.startWrite()
        try {
            strom.write(inhalt)
            datei.finishWrite(strom)
        } catch (e: Exception) {
            datei.failWrite(strom)
            throw e
        }
    }

    fun leeren() = datei.delete()

    private fun schluessel(): SecretKey {
        val speicher = KeyStore.getInstance(ANBIETER).apply { load(null) }
        (speicher.getKey(NAME, null) as? SecretKey)?.let { return it }
        return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, ANBIETER).run {
            init(
                KeyGenParameterSpec.Builder(NAME, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                    .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                    .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                    .setKeySize(256)
                    .build()
            )
            generateKey()
        }
    }

    private companion object {
        const val ANBIETER = "AndroidKeyStore"
        const val NAME = "sitzung"
        const val VERFAHREN = "AES/GCM/NoPadding"
        const val IV_LAENGE = 12
    }
}
