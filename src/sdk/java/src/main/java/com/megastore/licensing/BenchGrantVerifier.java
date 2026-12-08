package com.megastore.licensing;

import com.auth0.jwt.JWT;
import com.auth0.jwt.algorithms.Algorithm;
import com.auth0.jwt.exceptions.JWTVerificationException;
import com.fasterxml.jackson.core.JsonParser;
import com.fasterxml.jackson.databind.DeserializationFeature;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.IOException;
import java.math.BigInteger;
import java.security.*;
import java.security.interfaces.ECPublicKey;
import java.security.spec.*;
import java.time.Instant;
import java.util.Arrays;
import java.util.Base64;
import java.util.UUID;
import java.util.Collections;
import java.util.HashMap;
import java.util.Map;

/** Stateless verification of the v1 bench grant against a caller-supplied live equipment identity. */
public final class BenchGrantVerifier {
    private static final ObjectMapper JSON = new ObjectMapper()
        .enable(JsonParser.Feature.STRICT_DUPLICATE_DETECTION)
        .enable(DeserializationFeature.FAIL_ON_TRAILING_TOKENS);
    private static final Base64.Encoder ENCODER = Base64.getUrlEncoder().withoutPadding();
    private final Map<String, ECPublicKey> keys = new HashMap<>();

    public BenchGrantVerifier(byte[] trustedSpkiDer) throws GeneralSecurityException {
        this(Collections.singletonList(trustedSpkiDer));
    }

    public static BenchGrantVerifier withTrustedKeys(Iterable<byte[]> trustedKeys) throws GeneralSecurityException {
        return new BenchGrantVerifier(trustedKeys);
    }

    private BenchGrantVerifier(Iterable<byte[]> trustedKeys) throws GeneralSecurityException {
        AlgorithmParameters params = AlgorithmParameters.getInstance("EC");
        params.init(new ECGenParameterSpec("secp256r1"));
        ECParameterSpec p = params.getParameterSpec(ECParameterSpec.class);
        for (byte[] entry : trustedKeys) {
            byte[] der = entry.clone();
            ECPublicKey key = (ECPublicKey) KeyFactory.getInstance("EC").generatePublic(new X509EncodedKeySpec(der));
            ECParameterSpec k = key.getParams();
            require(p.getCurve().equals(k.getCurve()) && p.getGenerator().equals(k.getGenerator())
                && p.getOrder().equals(k.getOrder()) && p.getCofactor() == k.getCofactor(), "trusted key");
            String kid = ENCODER.encodeToString(MessageDigest.getInstance("SHA-256").digest(der));
            require(keys.put(kid, key) == null, "duplicate trusted key");
        }
        require(!keys.isEmpty(), "empty trust set");
    }

    public UUID verify(String token, String product, String model, String serial, String adapterScheme)
            throws GeneralSecurityException {
        return verifyAt(token, product, model, serial, adapterScheme, Instant.now().getEpochSecond());
    }

    // Package-private time injection for reproducible fixture checks on the target runtime.
    UUID verifyAt(String token, String product, String model, String serial, String adapterScheme, long now)
            throws GeneralSecurityException {
        require(token != null && token.length() <= 32768, "token size");
        String[] parts = token.split("\\.", -1);
        require(parts.length == 3, "compact format");
        JsonNode header = object(decode(parts[0]));
        require(header.size() == 3 && matches(header, "typ", "megastore-license+jwt")
            && matches(header, "alg", "ES256"), "header");
        ECPublicKey key = keys.get(header.path("kid").textValue());
        require(key != null, "header");
        byte[] payload = decode(parts[1]), signature = decode(parts[2]);
        require(signature.length == 64, "signature");
        for (int offset : new int[] {0, 32}) {
            BigInteger component = new BigInteger(1, Arrays.copyOfRange(signature, offset, offset + 32));
            require(component.signum() > 0 && component.compareTo(key.getParams().getOrder()) < 0, "signature");
        }
        try {
            Algorithm.ECDSA256(key, null).verify(JWT.decode(token));
        } catch (JWTVerificationException ex) {
            throw new GeneralSecurityException("signature", ex);
        }
        JsonNode c = object(payload);
        require(matches(c, "iss", "urn:megastore:licensing:bench"), "issuer");
        require(matches(c, "aud", product), "product");
        require(number(c, "schema") == 1 && number(c, "revision") > 0, "version");
        long start = number(c, "nbf"), end = number(c, "exp");
        require(number(c, "iat") == start && start >= 0 && end > start && end - start == 3600, "term");
        require(start <= now && now < end, "validity window");
        uuid(c, "sub");
        UUID id = uuid(c, "jti");
        JsonNode eq = c.path("equipment"), scheme = eq.path("identityScheme");
        require(matches(eq, "equipmentModelId", model) && matches(eq, "serialNumber", serial)
            && (scheme.isNull() || matches(eq, "identityScheme", adapterScheme)), "equipment");
        JsonNode features = c.path("features");
        require(features.isArray() && features.size() == 1 && "bench.verify".equals(features.get(0).textValue()), "features");
        return id;
    }

    private static JsonNode object(byte[] bytes) throws GeneralSecurityException {
        try {
            JsonNode node = JSON.readTree(bytes);
            require(node != null && node.isObject(), "JSON object");
            return node;
        } catch (IOException ex) { throw new GeneralSecurityException("JSON", ex); }
    }

    private static byte[] decode(String segment) throws GeneralSecurityException {
        try {
            byte[] bytes = Base64.getUrlDecoder().decode(segment);
            require(ENCODER.encodeToString(bytes).equals(segment), "encoding");
            return bytes;
        } catch (IllegalArgumentException ex) { throw new GeneralSecurityException("encoding", ex); }
    }

    private static boolean matches(JsonNode node, String field, String expected) {
        return expected != null && !expected.isEmpty() && expected.equals(node.path(field).textValue());
    }

    private static long number(JsonNode node, String field) throws GeneralSecurityException {
        JsonNode n = node.path(field);
        require(n.isIntegralNumber() && n.canConvertToLong(), field);
        return n.longValue();
    }

    private static UUID uuid(JsonNode node, String field) throws GeneralSecurityException {
        String value = node.path(field).asText("");
        try {
            UUID id = UUID.fromString(value);
            require(id.toString().equals(value) && !id.equals(new UUID(0, 0)), field);
            return id;
        } catch (IllegalArgumentException ex) { throw new GeneralSecurityException(field, ex); }
    }

    private static void require(boolean ok, String reason) throws GeneralSecurityException {
        if (!ok) throw new GeneralSecurityException(reason);
    }
}
