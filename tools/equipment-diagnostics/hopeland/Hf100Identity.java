import com.rfidread.Interface.IAsynchronousMessage;
import com.rfidread.Models.GPI_Model;
import com.rfidread.Models.Tag_Model;
import com.rfidread.RFIDReader;
import com.rfidread.ReaderConfig;

public final class Hf100Identity {
    // The SDK requires a listener. This diagnostic consumes only synchronous replies.
    private static final IAsynchronousMessage LISTENER = new IAsynchronousMessage() {
        public void WriteDebugMsg(String value) {}
        public void WriteLog(String value) {}
        public void PortConnecting(String value) {}
        public void PortClosing(String value) {}
        public void OutPutTags(Tag_Model value) {}
        public void OutPutTagsOver() {}
        public void GPIControlMsg(GPI_Model value) {}
        public void OutPutScanData(byte[] value) {}
    };

    public static void main(String[] args) {
        if (args.length < 2 || args.length > 3 || !args[0].matches("[A-Za-z0-9.-]+")
                || !args[1].matches("[0-9]{1,5}") || Integer.parseInt(args[1]) < 1
                || Integer.parseInt(args[1]) > 65535 || (args.length == 3 && args[2].isEmpty())) {
            System.err.println("Usage: Hf100Identity HOST PORT [PRINTED_SERIAL]");
            System.exit(2);
        }
        String endpoint = args[0] + ":" + args[1];
        int status;
        try {
            status = query(endpoint, args.length == 3 ? args[2] : null);
        } catch (RuntimeException | LinkageError error) {
            System.err.println("SDK failure: " + error);
            status = 5;
        }
        System.exit(status);
    }

    private static int query(String endpoint, String label) {
        if (!RFIDReader.CreateTcpConn(endpoint, LISTENER)) {
            System.err.println("Could not establish an SDK session at " + endpoint);
            return 3;
        }
        try {
            String serial = ReaderConfig.GetReaderBaseBandSerialNo(endpoint);
            if (serial == null || serial.trim().isEmpty() || serial.startsWith("-")) {
                System.err.println("Serial unavailable. SDK reply: " + printable(serial));
                return 4;
            }
            System.out.println("Baseband serial: [" + printable(serial) + "]");
            System.out.println("Length: " + serial.length());
            if (label == null) return 0;
            boolean matches = serial.equals(label);
            System.out.println("Exact label match: " + matches);
            return matches ? 0 : 1;
        } finally {
            RFIDReader.CloseConn(endpoint);
        }
    }

    private static String printable(String value) {
        if (value == null) return "<null>";
        StringBuilder result = new StringBuilder();
        for (char c : value.toCharArray()) {
            if (c < 32 || c > 126 || c == '\\') {
                result.append(String.format("\\u%04X", (int) c));
            } else {
                result.append(c);
            }
        }
        return result.toString();
    }
}
