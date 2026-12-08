package org.bedrockarchive.mobile;

import android.content.Context;
import android.os.LocaleList;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.HashMap;
import java.util.Locale;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

final class Strings {
    private static final Pattern ARGUMENT = Pattern.compile("\\{([0-9]+)\\}");
    private final Map<String, String> messages = new HashMap<>();

    Strings(Context context) {
        LocaleList locales = context.getResources().getConfiguration().getLocales();
        int selected = 0;
        for (int i = 0; i < locales.size() && selected == 0; i++) selected = column(locales.get(i));
        int column = selected == 0 ? 3 : selected;
        try (BufferedReader reader = new BufferedReader(new InputStreamReader(
                context.getAssets().open("strings.tsv"), StandardCharsets.UTF_8))) {
            reader.readLine();
            for (String line; (line = reader.readLine()) != null;) {
                String[] fields = line.split("\t", -1);
                if (fields.length != 8) throw new IOException("Invalid translation: " + fields[0]);
                messages.put(fields[0], fields[column]);
            }
        } catch (IOException error) {
            throw new IllegalStateException("Could not load translations", error);
        }
    }

    private static int column(Locale locale) {
        switch (locale.getLanguage()) {
            case "zh":
                if (locale.getScript().equals("Hans")) return 1;
                String region = locale.getCountry();
                return locale.getScript().equals("Hant") || region.equals("TW")
                        || region.equals("HK") || region.equals("MO") ? 2 : 1;
            case "fr": return 4;
            case "ru": return 5;
            case "es": return 6;
            case "ko": return 7;
            case "en": return 3;
            default: return 0;
        }
    }

    String get(String key, Object... arguments) {
        String template = messages.get(key);
        if (template == null) throw new IllegalArgumentException("Unknown translation: " + key);
        if (arguments.length == 0) return template;
        Matcher matches = ARGUMENT.matcher(template);
        StringBuffer output = new StringBuffer();
        while (matches.find()) {
            Object value = arguments[Integer.parseInt(matches.group(1))];
            matches.appendReplacement(output, Matcher.quoteReplacement(String.valueOf(value)));
        }
        return matches.appendTail(output).toString();
    }

    String describe(Throwable error) {
        if (error instanceof Problem) {
            Problem problem = (Problem) error;
            return get(problem.key, problem.arguments);
        }
        String description = error.getLocalizedMessage();
        return description == null ? error.getClass().getSimpleName() : description;
    }

    static final class Problem extends IOException {
        final String key;
        final Object[] arguments;

        Problem(String key, Object... arguments) {
            super(key);
            this.key = key;
            this.arguments = arguments;
        }
    }
}
