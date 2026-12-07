import com.megastore.licensing.BenchGrantVerifier;
import com.rfidread.RFIDReader;
import com.rfidread.ReaderConfig;

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Paths;
import java.util.UUID;

/** Single-operation bench client for a live HF100. */
public final class Hf100LiveCheck {
    private static String reply(String value, String field) {
        if (value == null || value.trim().isEmpty() || value.startsWith("-")) {
            throw new IllegalStateException("Reader did not return " + field);
        }
        return value;
    }

    private static void run(String endpoint) throws Exception {
        BenchGrantVerifier verifier = new BenchGrantVerifier(Files.readAllBytes(Paths.get("public.der")));
        String grant = new String(Files.readAllBytes(Paths.get("grant.jwt")), StandardCharsets.US_ASCII).trim();
        if (!RFIDReader.CreateTcpConn(endpoint, Hf100Identity.LISTENER)) {
            throw new IllegalStateException("Could not open reader connection");
        }
        try {
            String serial = reply(ReaderConfig.GetReaderBaseBandSerialNo(endpoint), "a serial");
            UUID id = verifier.verify(grant, "bench-app", "hopeland-hf100", serial,
                                      "hopeland.hf100.baseband-serial");
            String version = reply(ReaderConfig.GetReaderBaseBandSoftVersion(endpoint), "a firmware version");
            System.out.println("PASS: grant " + id + " authorized firmware read for " + serial + " (" + version + ")");
        } finally {
            RFIDReader.CloseConn(endpoint);
        }
    }

    public static void main(String[] args) {
        int status = 1;
        try {
            if (args.length != 2 || !args[0].matches("[A-Za-z0-9.-]+") || !args[1].matches("[0-9]{1,5}")) {
                throw new IllegalArgumentException("Expected reader HOST PORT");
            }
            int port = Integer.parseInt(args[1]);
            if (port < 1 || port > 65535) throw new IllegalArgumentException("Invalid port");
            run(args[0] + ":" + port);
            status = 0;
        } catch (Exception | LinkageError ex) {
            System.err.println("FAILED: " + ex);
        }
        System.exit(status);
    }
}
