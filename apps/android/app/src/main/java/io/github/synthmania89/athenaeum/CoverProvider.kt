package io.github.synthmania89.athenaeum

import android.content.ContentProvider
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Binder
import android.os.ParcelFileDescriptor
import java.io.FileNotFoundException

/** The covers, for the screen of a car: it takes pictures by address, and has no cookie of the server. Only for those that [House.trusts]. */
class CoverProvider : ContentProvider() {
    override fun onCreate() = true
    override fun openFile(uri: Uri, mode: String): ParcelFileDescriptor {
        val context = context ?: throw FileNotFoundException()
        val caller = callingPackage ?: ""
        if (mode != "r" || Binder.getCallingUid() != android.os.Process.myUid() && !House.trusts(context, caller, Binder.getCallingUid())) throw FileNotFoundException()
        val me = Binder.clearCallingIdentity()
        try { return ParcelFileDescriptor.open(House.cover(context, uri.lastPathSegment ?: "") ?: throw FileNotFoundException(), ParcelFileDescriptor.MODE_READ_ONLY) } finally { Binder.restoreCallingIdentity(me) }
    }
    override fun getType(uri: Uri) = "image/webp"
    override fun query(uri: Uri, projection: Array<String>?, selection: String?, args: Array<String>?, order: String?) = null
    override fun insert(uri: Uri, values: ContentValues?) = null
    override fun delete(uri: Uri, selection: String?, args: Array<String>?) = 0
    override fun update(uri: Uri, values: ContentValues?, selection: String?, args: Array<String>?) = 0

    companion object { fun of(context: Context, key: String?): Uri? = key?.let { Uri.parse("content://${context.packageName}.covers/$it") } }
}
