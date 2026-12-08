package org.bedrockarchive.mobile;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.DocumentsContract;
import android.text.SpannableString;
import android.text.Spanned;
import android.text.method.LinkMovementMethod;
import android.text.style.URLSpan;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;

import java.util.Locale;

public final class MainActivity extends Activity {
    private static final int PICK_FOLDER = 1;
    private static final int PICK_ZIP = 2;
    private static final int SAVE_ZIP = 3;
    private static final int PICK_APK = 4;
    private static final String UPSTREAM_URL = "https://github.com/bedrock-crustaceans/brarchive";

    private Strings strings;
    private int background;
    private int panelColor;
    private int border;
    private int textColor;
    private int muted;
    private int accent;
    private int onAccent;
    private boolean light;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable refresh = this::render;
    private Uri source;
    private int sourceRequest;
    private String sourceName;
    private Job job;
    private Job.State displayedState;
    private Button folderButton;
    private Button zipButton;
    private Button apkButton;
    private Button openFolderButton;
    private Button openZipButton;
    private Button cancelButton;
    private Switch pretty;
    private TextView status;
    private ProgressBar progress;

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        strings = new Strings(this);
        light = getPreferences(MODE_PRIVATE).getBoolean("light", false);
        background = light ? 0xfff0f7f1 : 0xff101916;
        panelColor = light ? 0xffffffff : 0xff1a2a23;
        border = light ? 0xffa5baab : 0xff3d5549;
        textColor = light ? 0xff162a21 : 0xffedf6ef;
        muted = light ? 0xff4b6355 : 0xffb4c6bc;
        accent = light ? 0xff246841 : 0xff9ee3a8;
        onAccent = light ? Color.WHITE : background;
        getWindow().setStatusBarColor(background);
        getWindow().setNavigationBarColor(background);
        getWindow().getDecorView().setSystemUiVisibility(light
                ? View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR : 0);
        job = (Job) getLastNonConfigurationInstance();
        if (saved != null) {
            source = saved.getParcelable("source");
            sourceRequest = saved.getInt("sourceRequest");
            sourceName = saved.getString("name");
        }
        createScreen(saved == null || saved.getBoolean("pretty", true));
    }

    @Override protected void onStart() {
        super.onStart();
        render();
    }

    @Override protected void onStop() {
        handler.removeCallbacks(refresh);
        super.onStop();
    }

    @Override public Object onRetainNonConfigurationInstance() {
        return job;
    }

    @Override protected void onSaveInstanceState(Bundle output) {
        super.onSaveInstanceState(output);
        output.putParcelable("source", source);
        output.putInt("sourceRequest", sourceRequest);
        output.putString("name", sourceName);
        output.putBoolean("pretty", pretty.isChecked());
    }

    @Override protected void onDestroy() {
        if (isFinishing() && job != null && !job.state.finished) job.cancel();
        super.onDestroy();
    }

    private void createScreen(boolean format) {
        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setBackgroundColor(background);
        LinearLayout page = column();
        page.setPadding(dp(24), dp(34), dp(24), dp(30));
        scroll.addView(page);
        setContentView(scroll);

        LinearLayout header = new LinearLayout(this);
        header.setGravity(Gravity.CENTER_VERTICAL);
        TextView title = label(strings.get("app_title"), 28, textColor);
        title.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        header.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        Button theme = button(light ? "☾" : "☀", false);
        theme.setTextSize(24);
        theme.setPadding(0, 0, 0, 0);
        theme.setMinWidth(0);
        theme.setContentDescription(light ? strings.get("dark_mode") : strings.get("light_mode"));
        theme.setOnClickListener(view -> {
            getPreferences(MODE_PRIVATE).edit().putBoolean("light", !light).apply();
            recreate();
        });
        header.addView(theme, new LinearLayout.LayoutParams(dp(52), dp(52)));
        add(page, header, 0);
        add(page, label(strings.get("android_intro"), 16, muted), 10);

        LinearLayout choices = panel();
        add(page, choices, 26);
        TextView heading = label(strings.get("choose_source"), 21, textColor);
        heading.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        add(choices, heading, 0);
        folderButton = button(strings.get("choose_folder"), true);
        folderButton.setOnClickListener(view -> pick(PICK_FOLDER));
        add(choices, folderButton, 16);
        zipButton = button(strings.get("choose_zip"), false);
        zipButton.setOnClickListener(view -> pick(PICK_ZIP));
        add(choices, zipButton, 10);
        apkButton = button(strings.get("extract_apk"), false);
        apkButton.setOnClickListener(view -> pick(PICK_APK));
        add(choices, apkButton, 10);
        openFolderButton = button(strings.get("open_selected_folder"), false);
        openFolderButton.setVisibility(sourceRequest == PICK_FOLDER && source != null && DocumentsContract.isTreeUri(source)
                ? View.VISIBLE : View.GONE);
        openFolderButton.setOnClickListener(view -> openSelectedFolder());
        add(choices, openFolderButton, 10);

        pretty = new Switch(this);
        pretty.setText(strings.get("format_json"));
        pretty.setTextSize(16);
        pretty.setTextColor(textColor);
        pretty.setChecked(format);
        pretty.setGravity(Gravity.CENTER_VERTICAL);
        pretty.setMinHeight(dp(48));
        pretty.setThumbTintList(new ColorStateList(
                new int[][]{new int[]{android.R.attr.state_checked}, new int[]{}},
                new int[]{accent, muted}));
        add(choices, pretty, 14);
        add(choices, label(strings.get("format_note"), 14, muted), 0);

        LinearLayout details = panel();
        add(page, details, 16);
        status = label(strings.get("android_ready"), 15, textColor);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        add(details, status, 0);
        progress = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        progress.setProgressTintList(ColorStateList.valueOf(accent));
        progress.setIndeterminateTintList(ColorStateList.valueOf(accent));
        add(details, progress, 12);
        progress.setVisibility(View.GONE);
        cancelButton = button(strings.get("cancel"), false);
        cancelButton.setOnClickListener(view -> {
            if (job != null) job.cancel();
            render();
        });
        add(details, cancelButton, 12);
        cancelButton.setVisibility(View.GONE);
        openZipButton = button(strings.get("open_output_zip"), false);
        openZipButton.setVisibility(View.GONE);
        openZipButton.setOnClickListener(view -> {
            if (!openWith(job.completedOutput(), "application/zip")) {
                Toast.makeText(this, strings.get("no_zip_app"), Toast.LENGTH_LONG).show();
            }
        });
        add(details, openZipButton, 12);

        TextView version = label(apkVersion(), 14, muted);
        add(page, version, 22);
        String project = strings.get("project");
        String tagLabel = strings.get("upstream", Archive.UPSTREAM_TAG);
        SpannableString upstream = new SpannableString(project + " · " + tagLabel);
        upstream.setSpan(new URLSpan(UPSTREAM_URL), 0, project.length(), Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
        upstream.setSpan(new URLSpan(UPSTREAM_URL + "/tree/" + Archive.UPSTREAM_TAG),
                upstream.length() - tagLabel.length(), upstream.length(), Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
        TextView projectLink = label("", 14, muted);
        projectLink.setText(upstream);
        projectLink.setLinkTextColor(accent);
        projectLink.setMovementMethod(LinkMovementMethod.getInstance());
        projectLink.setGravity(Gravity.CENTER_VERTICAL);
        projectLink.setMinHeight(dp(48));
        add(page, projectLink, 0);
    }

    private String apkVersion() {
        try {
            return strings.get("apk_version", "v" + getPackageManager().getPackageInfo(getPackageName(), 0).versionName);
        } catch (PackageManager.NameNotFoundException error) {
            return strings.get("apk_version_unknown");
        }
    }

    private void openSelectedFolder() {
        Uri folder = DocumentsContract.buildDocumentUriUsingTree(
                source, DocumentsContract.getTreeDocumentId(source));
        if (openWith(folder, DocumentsContract.Document.MIME_TYPE_DIR)) return;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE)
                    .putExtra(DocumentsContract.EXTRA_INITIAL_URI, folder);
            try {
                startActivity(picker);
                return;
            } catch (ActivityNotFoundException | SecurityException ignored) {
                // Some devices provide no document picker.
            }
        }
        Toast.makeText(this, strings.get("no_folder_app"), Toast.LENGTH_LONG).show();
    }

    private boolean openWith(Uri uri, String mimeType) {
        Intent view = new Intent(Intent.ACTION_VIEW)
                .setDataAndType(uri, mimeType)
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        if (view.resolveActivity(getPackageManager()) != null) {
            try {
                startActivity(Intent.createChooser(view, strings.get("open_with")));
                return true;
            } catch (ActivityNotFoundException | SecurityException ignored) {
                // A compatible handler may have disappeared or rejected the document.
            }
        }
        return false;
    }

    private void pick(int request) {
        boolean folder = request == PICK_FOLDER;
        Intent selector = new Intent(folder ? Intent.ACTION_OPEN_DOCUMENT_TREE : Intent.ACTION_OPEN_DOCUMENT);
        selector.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        if (!folder) {
            selector.addCategory(Intent.CATEGORY_OPENABLE);
            // Providers sometimes label ZIPs and APKs as application/octet-stream.
            selector.setType("*/*");
        }
        try {
            startActivityForResult(selector, request);
        } catch (RuntimeException error) {
            status.setText(strings.get("picker_failed"));
        }
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (result != RESULT_OK || data == null || data.getData() == null) return;
        if (request == PICK_FOLDER || request == PICK_ZIP || request == PICK_APK) {
            source = data.getData();
            sourceRequest = request;
            boolean fromFolder = request == PICK_FOLDER;
            openFolderButton.setVisibility(fromFolder && DocumentsContract.isTreeUri(source)
                    ? View.VISIBLE : View.GONE);
            sourceName = DeviceFiles.name(getContentResolver(), source, fromFolder);
            String stem = sourceName;
            String extension = request == PICK_APK ? ".apk" : ".zip";
            if (!fromFolder && stem.toLowerCase(Locale.ROOT).endsWith(extension)) {
                stem = stem.substring(0, stem.length() - 4);
            }
            Intent save = new Intent(Intent.ACTION_CREATE_DOCUMENT)
                    .addCategory(Intent.CATEGORY_OPENABLE)
                    .setType("application/zip")
                    .putExtra(Intent.EXTRA_TITLE, stem + (request == PICK_APK ? "-packs.zip" : "-unpacked.zip"))
                    .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
            try {
                startActivityForResult(save, SAVE_ZIP);
            } catch (RuntimeException error) {
                status.setText(strings.get("save_failed"));
            }
        } else if (request == SAVE_ZIP && source != null) {
            Uri destination = data.getData();
            if (DeviceFiles.sameDocument(source, destination)) {
                status.setText(strings.get("choose_other_output"));
                return;
            }
            String outputName = DeviceFiles.name(getContentResolver(), destination, false);
            Job.Source type = sourceRequest == PICK_FOLDER ? Job.Source.FOLDER
                    : sourceRequest == PICK_APK ? Job.Source.APK : Job.Source.ZIP;
            job = new Job(getApplicationContext(), strings, source, destination, type, pretty.isChecked(), outputName);
            job.start();
            render();
        }
    }

    private void render() {
        handler.removeCallbacks(refresh);
        if (job == null) return;
        Job.State state = job.state;
        boolean running = !state.finished;
        folderButton.setEnabled(!running);
        zipButton.setEnabled(!running);
        apkButton.setEnabled(!running);
        pretty.setEnabled(!running);
        progress.setVisibility(running ? View.VISIBLE : View.GONE);
        cancelButton.setVisibility(running ? View.VISIBLE : View.GONE);
        openZipButton.setVisibility(job.completedOutput() != null ? View.VISIBLE : View.GONE);
        cancelButton.setEnabled(!job.isCancelling());
        cancelButton.setText(job.isCancelling() ? strings.get("cancelling") : strings.get("cancel"));
        if (state != displayedState) {
            status.setText(state.total == 0 || !running ? state.text
                    : state.text + "\n" + state.done + " / " + state.total);
            displayedState = state;
            progress.setIndeterminate(state.total == 0);
            if (state.total > 0) {
                progress.setMax(state.total);
                progress.setProgress(state.done);
            }
        }
        if (running) {
            getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
            handler.postDelayed(refresh, 250);
        } else {
            getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        }
    }

    private LinearLayout column() {
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        return layout;
    }

    private LinearLayout panel() {
        LinearLayout layout = column();
        layout.setBackground(shape(panelColor, border, 18));
        layout.setPadding(dp(16), dp(16), dp(16), dp(16));
        return layout;
    }

    private TextView label(String text, int size, int color) {
        TextView view = new TextView(this);
        view.setText(text);
        view.setTextSize(size);
        view.setTextColor(color);
        return view;
    }

    private Button button(String text, boolean primary) {
        Button button = new Button(this);
        button.setText(text);
        button.setAllCaps(false);
        button.setTextSize(16);
        button.setTextColor(primary ? onAccent : textColor);
        button.setMinHeight(dp(52));
        button.setBackground(new RippleDrawable(
                ColorStateList.valueOf(primary || light ? 0x30000000 : 0x25ffffff),
                shape(primary ? accent : Color.TRANSPARENT, primary ? accent : border, 12), null));
        return button;
    }

    private GradientDrawable shape(int fill, int stroke, int radius) {
        GradientDrawable shape = new GradientDrawable();
        shape.setColor(fill);
        shape.setCornerRadius(dp(radius));
        shape.setStroke(dp(1), stroke);
        return shape;
    }

    private void add(LinearLayout parent, View child, int top) {
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        params.topMargin = dp(top);
        parent.addView(child, params);
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
