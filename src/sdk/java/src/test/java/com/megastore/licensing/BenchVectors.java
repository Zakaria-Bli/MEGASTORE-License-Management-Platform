package com.megastore.licensing;

import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Paths;
import java.security.GeneralSecurityException;
import java.util.UUID;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

public final class BenchVectors {
    interface Trial { void run() throws Exception; }

    static void rejects(String reason, Trial trial) throws Exception {
        try { trial.run(); }
        catch (GeneralSecurityException ex) {
            if (!reason.equals(ex.getMessage())) throw ex;
            System.out.println("PASS: denied " + reason);
            return;
        }
        throw new AssertionError("Unexpected acceptance: " + reason);
    }

    public static void main(String[] args) throws Exception {
        JsonNode fixture = new ObjectMapper().readTree(Files.readAllBytes(Paths.get("fixture.json")));
        String product = fixture.get("product").textValue(), model = fixture.get("model").textValue();
        String serial = fixture.get("serial").textValue(), scheme = fixture.get("scheme").textValue();
        long start = fixture.get("issuedAt").longValue();
        String token = new String(Files.readAllBytes(Paths.get("grant.jwt")), StandardCharsets.US_ASCII).trim();
        BenchGrantVerifier verifier = new BenchGrantVerifier(Files.readAllBytes(Paths.get("public.der")));
        UUID id = verifier.verifyAt(token, product, model, serial, scheme, start);
        if (!id.toString().equals(fixture.get("grantId").textValue())) throw new AssertionError("grant ID");
        System.out.println("PASS: ASP.NET fixture at issuance time on Java " + System.getProperty("java.runtime.version"));
        int signature = token.lastIndexOf('.') + 1;
        String modified = token.substring(0, signature) + (token.charAt(signature) == 'A' ? 'B' : 'A')
            + token.substring(signature + 1);
        rejects("signature", () -> verifier.verifyAt(modified, product, model, serial, scheme, start));
        rejects("validity window", () -> verifier.verifyAt(token, product, model, serial, scheme, start - 1));
        rejects("validity window", () -> verifier.verifyAt(token, product, model, serial, scheme, start + 3600));
        rejects("product", () -> verifier.verifyAt(token, product + "-other", model, serial, scheme, start));
        rejects("equipment", () -> verifier.verifyAt(token, product, model, serial + "-other", scheme, start));
        if (args.length == 1 && "--live".equals(args[0])) {
            verifier.verify(token, product, model, serial, scheme);
            System.out.println("PASS: fresh grant at current time");
        }
    }
}
