// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

package lab.dice;

import javacard.framework.*;
import javacard.security.CryptoException;
import javacard.security.RandomData;

/** Java Card 3.0.5. No keys, incoming data, or persistent draw counters. */
public final class CyberDice extends Applet {
    private static final short LIMIT = 240;
    private final RandomData rng;
    private final byte[] out;
    private final byte[] pool;

    private CyberDice() {
        rng = RandomData.getInstance(RandomData.ALG_TRNG);
        if (rng.getAlgorithm() != RandomData.ALG_TRNG)
            ISOException.throwIt((short)0x6A81);
        out = JCSystem.makeTransientByteArray(LIMIT, JCSystem.CLEAR_ON_DESELECT);
        pool = JCSystem.makeTransientByteArray((short)64, JCSystem.CLEAR_ON_DESELECT);
    }

    public static void install(byte[] b, short p, byte n) {
        CyberDice d = new CyberDice();
        d.register(b, (short)(p+1), b[p]);
    }

    public void process(APDU a) {
        if (selectingApplet()) return;
        byte[] b = a.getBuffer();
        if (b[ISO7816.OFFSET_CLA] != (byte)0x80)
            ISOException.throwIt(ISO7816.SW_CLA_NOT_SUPPORTED);
        byte ins = b[ISO7816.OFFSET_INS];
        short sides = Util.getShort(b, ISO7816.OFFSET_P1);
        short n = a.setOutgoing();
        if (ins == (byte)0x10) {
            if (sides != 0) ISOException.throwIt(ISO7816.SW_INCORRECT_P1P2);
            if (n < 8) ISOException.throwIt((short)0x6C08);
            out[0]='D'; out[1]='I'; out[2]='C'; out[3]='E';
            out[4]=1; out[5]=rng.getAlgorithm(); out[6]=(byte)LIMIT; out[7]=2;
            n=8;
        } else {
            if (ins != (byte)0x20 && ins != (byte)0x30)
                ISOException.throwIt(ISO7816.SW_INS_NOT_SUPPORTED);
            if (n < 1 || n > LIMIT) ISOException.throwIt(ISO7816.SW_WRONG_LENGTH);
            try {
                if (ins == (byte)0x20) {
                    if (sides != 0) ISOException.throwIt(ISO7816.SW_INCORRECT_P1P2);
                    rng.nextBytes(out, (short)0, n);
                } else {
                    if (sides < 2) ISOException.throwIt(ISO7816.SW_INCORRECT_P1P2);
                    if ((short)(n & 1) != 0) ISOException.throwIt(ISO7816.SW_WRONG_LENGTH);
                    roll(sides, n);
                }
            } catch (CryptoException e) { ISOException.throwIt((short)0x6F01); }
        }
        a.setOutgoingLength(n);
        a.sendBytesLong(out, (short)0, n);
    }

    private void roll(short sides, short n) {
        // 32768 cannot be represented as a positive Java Card short.
        short excess = (short)((short)((short)(32767 % sides) + 1) % sides);
        short last = (short)(32767 - excess);
        short pos = 0;
        short attempts = 0;
        while (pos < n) {
            if (++attempts > 96) ISOException.throwIt((short)0x6F02);
            short chunk = (short)(n - pos);
            if (chunk > 64) chunk = 64;
            if (chunk < 8) chunk = 8;
            rng.nextBytes(pool, (short)0, chunk);
            for (short j=0; j<chunk && pos<n; j+=2) {
                short v = (short)(Util.getShort(pool, j) & 0x7FFF);
                if (v <= last) pos = Util.setShort(out, pos, (short)((short)(v % sides) + 1));
            }
        }
    }
}
