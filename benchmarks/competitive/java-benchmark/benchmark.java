import org.dellroad.hl7.HL7Message;

import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.util.concurrent.TimeUnit;

/**
 * Simple throughput benchmark for HL7 parsing in Java using hl7lib
 * (org.dellroad:hl7lib).
 *
 * Parses an HL7 ORM message, extracts patient fields, serializes to JSON.
 * Uses System.nanoTime() for wall-clock timing (no benchmark library).
 * Supports single-threaded and multi-threaded runs via command-line argument.
 * Output format: java|parse|{thread_count}|{ops}|{avg_total_us}|{avg_read_us}|{avg_json_us}
 *
 * NOTE on hl7lib field semantics:
 *  - hl7lib expects HL7 messages to use '\r' as the segment terminator, so the
 *    sample file (which uses '\n') is normalized before parsing.
 *  - hl7lib uses 0-based field arrays where index 0 is the segment name. For the
 *    MSH segment this shifts standard field numbers by one (MSH.1 holds the
 *    encoding characters), so standard MSH.3/MSH.4/MSH.5 are read via
 *    hl7lib "MSH.4"/"MSH.5"/"MSH.6". For non-MSH segments the numbering lines up
 *    with standard 1-based HL7 field numbers (PID.7, PID.8, PID.5.1 work directly).
 *  - HL7Message.get("SEG.N.C") returns a single component (component 0 if omitted),
 *    so MSH.9 yields only the first component ("ORM") rather than the full
 *    composite field ("ORM^O01") as HAPI/.NET/Python return.
 */
public class benchmark {

    // Each entry: {JSON key, hl7lib field expression}
    private static final String[][] FIELDS = {
        {"MSH.3", "MSH.4"},   // sending facility (hl7lib MSH off-by-one)
        {"MSH.4", "MSH.5"},   // receiving application
        {"MSH.5", "MSH.6"},   // receiving facility
        {"MSH.9", "MSH.9"},   // message type (first component only)
        {"PID.7", "PID.7"},   // date of birth
        {"PID.8", "PID.8"},   // sex
        {"PID.5.1", "PID.5.1"} // patient family name
    };

    private static final String SAMPLE_MESSAGE;

    static {
        String msg = null;
        try {
            Path dataFile = findDataFile();
            msg = new String(Files.readAllBytes(dataFile));
            // HL7 requires '\r' as the segment terminator; normalize '\n' -> '\r'
            msg = msg.replace("\n", "\r");
        } catch (Exception e) {
            System.err.println("Could not find/read data/orm-sample.hl7: " + e.getMessage());
        }
        SAMPLE_MESSAGE = msg;
    }

    private static Path findDataFile() throws Exception {
        Path dir = Paths.get(".").toRealPath();
        while (true) {
            Path candidate = dir.resolve("data").resolve("orm-sample.hl7");
            if (Files.exists(candidate)) {
                return candidate;
            }
            Path parent = dir.getParent();
            if (parent == null || parent.equals(dir)) {
                throw new Exception("Could not find data/orm-sample.hl7");
            }
            dir = parent;
        }
    }

    /** Extract a field value from a parsed hl7lib message using a hl7lib field expression. */
    private static String extractField(HL7Message msg, String expr) {
        try {
            return msg.get(expr);
        } catch (Exception e) {
            return null;
        }
    }

    private static long[] runOnce() {
        long t0 = System.nanoTime();

        // Phase 1: Read/Parse HL7 message (hl7lib parses on construction)
        org.dellroad.hl7.HL7Message parsed;
        try {
            parsed = new org.dellroad.hl7.HL7Message(SAMPLE_MESSAGE);
        } catch (org.dellroad.hl7.HL7ContentException e) {
            throw new IllegalStateException("Failed to parse sample message", e);
        }
        long t1 = System.nanoTime();

        // Phase 2: Extract fields and serialize to JSON
        StringBuilder json = new StringBuilder("{");
        for (int i = 0; i < FIELDS.length; i++) {
            if (i > 0) json.append(",");
            json.append("\"").append(FIELDS[i][0]).append("\":");
            String v = extractField(parsed, FIELDS[i][1]);
            json.append(v == null ? "null" : "\"" + escapeJson(v) + "\"");
        }
        json.append("}");
        long t2 = System.nanoTime();

        return new long[]{t1 - t0, t2 - t1, (t1 - t0) + (t2 - t1)};
    }

    private static String escapeJson(String s) {
        return s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\n", "\\n").replace("\r", "\\r").replace("\t", "\\t");
    }

    private static long[] runSingle(long runEndNs) {
        long startNs = System.nanoTime();
        long iterations = 0;
        long totalReadNs = 0, totalJsonNs = 0;

        while (System.nanoTime() < runEndNs) {
            long[] r = runOnce();
            totalReadNs += r[0];
            totalJsonNs += r[1];
            iterations++;
        }

        return new long[]{iterations, System.nanoTime() - startNs, totalReadNs, totalJsonNs};
    }

    private static long[] worker(long runEndNs) {
        long iterations = 0;
        long readNs = 0, jsonNs = 0;
        while (System.nanoTime() < runEndNs) {
            long[] r = runOnce();
            readNs += r[0];
            jsonNs += r[1];
            iterations++;
        }
        return new long[]{iterations, readNs, jsonNs};
    }

    private static long[] runMulti(long runEndNs, int threadCount) throws InterruptedException {
        long startNs = System.nanoTime();
        Thread[] threads = new Thread[threadCount];
        long[][] results = new long[threadCount][3];

        for (int i = 0; i < threadCount; i++) {
            final long end = runEndNs;
            final int idx = i;
            threads[i] = new Thread(() -> {
                long[] r = worker(end);
                results[idx][0] = r[0];
                results[idx][1] = r[1];
                results[idx][2] = r[2];
            });
            threads[i].start();
        }
        for (int i = 0; i < threadCount; i++) {
            threads[i].join();
        }

        long totalIterations = 0, totalReadNs = 0, totalJsonNs = 0;
        for (int i = 0; i < threadCount; i++) {
            totalIterations += results[i][0];
            totalReadNs += results[i][1];
            totalJsonNs += results[i][2];
        }
        return new long[]{totalIterations, System.nanoTime() - startNs, totalReadNs, totalJsonNs};
    }

    private static void printResults(int threadCount, long iterations, long wallNs, long totalReadNs, long totalJsonNs) {
        double wallUs = wallNs / 1000.0;
        long opsPerSec = wallUs > 0 ? (long) (iterations * 1_000_000.0 / wallUs) : 0;
        String avgTotalUs = iterations > 0 ? String.format("%.3f", wallUs / iterations) : "0.000";

        long phaseSumNs = totalReadNs + totalJsonNs;
        String avgReadUs, avgJsonUs;
        if (phaseSumNs > 0 && iterations > 0) {
            double share = wallUs / iterations;
            avgReadUs = String.format("%.3f", share * ((double) totalReadNs / phaseSumNs));
            avgJsonUs = String.format("%.3f", share * ((double) totalJsonNs / phaseSumNs));
        } else {
            avgReadUs = "0.000";
            avgJsonUs = "0.000";
        }

        System.out.printf("java|parse|%d|%d|%s|%s|%s%n", threadCount, opsPerSec, avgTotalUs, avgReadUs, avgJsonUs);
    }

    public static void main(String[] args) throws Exception {
        int threadCount = 1;
        if (args.length > 0) {
            try {
                threadCount = Integer.parseInt(args[0]);
                if (threadCount < 1) threadCount = 1;
            } catch (NumberFormatException e) {
                threadCount = 1;
            }
        }

        if (SAMPLE_MESSAGE == null) {
            System.err.println("No sample message loaded.");
            System.exit(1);
        }

        long warmupEndNs = System.nanoTime() + TimeUnit.SECONDS.toNanos(2);
        while (System.nanoTime() < warmupEndNs) {
            runOnce();
        }

        long runEndNs = System.nanoTime() + TimeUnit.SECONDS.toNanos(10);

        if (threadCount <= 1) {
            long[] r = runSingle(runEndNs);
            printResults(1, r[0], r[1], r[2], r[3]);
        } else {
            long[] r = runMulti(runEndNs, threadCount);
            printResults(threadCount, r[0], r[1], r[2], r[3]);
        }
    }
}
