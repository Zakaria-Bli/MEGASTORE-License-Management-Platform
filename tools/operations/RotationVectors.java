package com.megastore.licensing;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import java.nio.file.Files;
import java.nio.file.Paths;
import java.security.GeneralSecurityException;
import java.util.*;

public final class RotationVectors {
    public static void main(String[] args) throws Exception {
        JsonNode f = new ObjectMapper().readTree(Files.readAllBytes(Paths.get("rotation.json")));
        for (JsonNode phase : f.get("phases")) {
            List<byte[]> keys = new ArrayList<>();
            for (JsonNode name : phase.get("keys"))
                keys.add(Files.readAllBytes(Paths.get(name.textValue() + ".der")));
            BenchGrantVerifier verifier = BenchGrantVerifier.withTrustedKeys(keys);
            Set<String> accepted = new HashSet<>();
            for (JsonNode name : phase.get("accepted")) accepted.add(name.textValue());
            Iterator<Map.Entry<String, JsonNode>> grants = f.get("grants").fields();
            while (grants.hasNext()) {
                Map.Entry<String, JsonNode> entry = grants.next();
                JsonNode grant = entry.getValue();
                try {
                    UUID id = verifier.verifyAt(grant.get("token").textValue(), "trial", "model", "unit", null,
                        f.get("time").longValue());
                    if (!accepted.contains(entry.getKey()) || !id.toString().equals(grant.get("id").textValue()))
                        throw new AssertionError(entry.getKey());
                } catch (GeneralSecurityException ex) {
                    if (accepted.contains(entry.getKey())) throw ex;
                }
            }
            System.out.println("PASS Java: " + phase.get("name").textValue());
        }
    }
}
