package org.bedrockarchive.mobile;
import java.io.IOException;
final class Strings {
  String get(String key, Object... args) { return key + java.util.Arrays.toString(args); }
  String describe(Throwable error) { return error.toString(); }
  static final class Problem extends IOException {
    Problem(String key, Object... args) { super(key + java.util.Arrays.toString(args)); }
  }
}
