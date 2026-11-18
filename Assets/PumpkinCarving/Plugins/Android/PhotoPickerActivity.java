package com.pumpkincarving.photo;

import android.app.Activity;
import android.content.ContentValues;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.ImageDecoder;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.MediaStore;
import android.util.Size;

import com.unity3d.player.UnityPlayer;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;

/**
 * Picks a photo from the headset's gallery (the system Photo Picker; no storage permission needed)
 * or takes one with the headset's camera app, scales it to at most 1024 px, and hands Unity the
 * path of a JPEG in the app's cache ("ok:<path>", "cancel" or "error:<message>" to
 * PhotoBridge.OnPhoto). Started by Carve-o-Lantern's PhotoBridge with extra "mode" = pick | camera.
 */
public class PhotoPickerActivity extends Activity {
    static final int PICK = 1, CAPTURE = 2;
    static final int MAX_SIDE = 1024;
    Uri captureUri;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null) {
            String saved = state.getString("captureUri");
            if (saved != null) captureUri = Uri.parse(saved);
            return;
        }
        String mode = getIntent().getStringExtra("mode");
        try {
            if ("camera".equals(mode)) {
                ContentValues v = new ContentValues();
                v.put(MediaStore.Images.Media.DISPLAY_NAME, "pumpkin-photo-" + System.currentTimeMillis() + ".jpg");
                v.put(MediaStore.Images.Media.MIME_TYPE, "image/jpeg");
                v.put(MediaStore.Images.Media.RELATIVE_PATH, "Pictures/Carve-o-Lantern");
                captureUri = getContentResolver().insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, v);
                Intent i = new Intent(MediaStore.ACTION_IMAGE_CAPTURE);
                i.putExtra(MediaStore.EXTRA_OUTPUT, captureUri);
                i.addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION | Intent.FLAG_GRANT_READ_URI_PERMISSION);
                startActivityForResult(i, CAPTURE);
            } else {
                Intent i;
                if (Build.VERSION.SDK_INT >= 33) {
                    i = new Intent(MediaStore.ACTION_PICK_IMAGES);
                } else {
                    i = new Intent(Intent.ACTION_GET_CONTENT);
                    i.addCategory(Intent.CATEGORY_OPENABLE);
                }
                i.setType("image/*");
                startActivityForResult(i, PICK);
            }
        } catch (Exception e) {
            send("error:" + e.getMessage());
            finish();
        }
    }

    @Override
    protected void onSaveInstanceState(Bundle out) {
        super.onSaveInstanceState(out);
        if (captureUri != null) out.putString("captureUri", captureUri.toString());
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        Uri uri = null;
        if (result == RESULT_OK) uri = request == CAPTURE ? captureUri : (data != null ? data.getData() : null);
        else if (request == CAPTURE && captureUri != null) {
            try { getContentResolver().delete(captureUri, null, null); } catch (Exception ignored) { }
        }
        if (uri == null) {
            send("cancel");
            finish();
            return;
        }
        try {
            Bitmap bmp = decode(uri);
            File out = new File(getCacheDir(), "picked-" + System.currentTimeMillis() + ".jpg");
            FileOutputStream fos = new FileOutputStream(out);
            bmp.compress(Bitmap.CompressFormat.JPEG, 92, fos);
            fos.close();
            send("ok:" + out.getAbsolutePath());
        } catch (Exception e) {
            send("error:" + e.getMessage());
        }
        finish();
    }

    Bitmap decode(Uri uri) throws Exception {
        if (Build.VERSION.SDK_INT >= 28) {
            ImageDecoder.Source src = ImageDecoder.createSource(getContentResolver(), uri);
            // ImageDecoder applies the photo's EXIF rotation.
            return ImageDecoder.decodeBitmap(src, new ImageDecoder.OnHeaderDecodedListener() {
                @Override
                public void onHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source) {
                    Size s = info.getSize();
                    float k = Math.min(1f, MAX_SIDE / (float) Math.max(s.getWidth(), s.getHeight()));
                    decoder.setTargetSize(Math.max(1, Math.round(s.getWidth() * k)), Math.max(1, Math.round(s.getHeight() * k)));
                    decoder.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE);
                }
            });
        }
        BitmapFactory.Options o = new BitmapFactory.Options();
        o.inJustDecodeBounds = true;
        InputStream in = getContentResolver().openInputStream(uri);
        BitmapFactory.decodeStream(in, null, o);
        in.close();
        int sample = 1;
        while (Math.max(o.outWidth, o.outHeight) / sample > MAX_SIDE * 2) sample *= 2;
        o = new BitmapFactory.Options();
        o.inSampleSize = sample;
        in = getContentResolver().openInputStream(uri);
        Bitmap b = BitmapFactory.decodeStream(in, null, o);
        in.close();
        float k = Math.min(1f, MAX_SIDE / (float) Math.max(b.getWidth(), b.getHeight()));
        return k < 1f ? Bitmap.createScaledBitmap(b, Math.round(b.getWidth() * k), Math.round(b.getHeight() * k), true) : b;
    }

    static void send(String msg) {
        try { UnityPlayer.UnitySendMessage("PhotoBridge", "OnPhoto", msg); } catch (Throwable ignored) { }
    }
}
