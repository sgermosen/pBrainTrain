import java.util.jar.JarFile;
import java.util.stream.Stream;

/** Starts pepk.jar, the first argument, with the rest of them and the password, which comes in the environment: a command line can be read by any other program. */
class PlayKey {
    public static void main(String[] args) throws Exception {
        String tool;
        try (var jar = new JarFile(args[0])) {
            tool = jar.getManifest().getMainAttributes().getValue("Main-Class");
        }
        var password = System.getenv("ANDROID_KEYSTORE_PASSWORD");
        var all = Stream.concat(Stream.of(args).skip(1), Stream.of("--keystore-pass=" + password, "--key-pass=" + password)).toArray(String[]::new);
        Class.forName(tool).getMethod("main", String[].class).invoke(null, (Object) all);
    }
}
