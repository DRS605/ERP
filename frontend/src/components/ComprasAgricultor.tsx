import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { descargarDocumentoCompra, referenciaDocumento, type DocumentoExpedido } from "../lib/documentosCompra";
import { Enlace } from "./Enlace";

/** Una compra al agricultor (un gasto de su ficha de proveedor) con el documento que le expidió la empresa. */
interface CompraAgricultor {
  id: string;
  fecha: string;
  concepto: string;
  baseImponible: number;
  porcentajeIva: number;
  cuotaIva: number;
  retencionIrpf: number;
  total: number;
  estado: string;
  numeroFacturaProveedor: string | null;
  numeroCompleto?: string | null;
  documentoExpedido?: DocumentoExpedido | null;
  firmadoEn?: string | null;
}

interface Pagina {
  elementos: CompraAgricultor[];
  total: number;
}

interface Props {
  /** Ficha de proveedor con la que se le compra. */
  proveedorId: string;
  /** En el REAGP lo que se le paga es compensación (recibos); en régimen general, IVA (facturas o autofacturas). */
  reagp: boolean;
}

/**
 * Compras hechas al agricultor con su ficha de proveedor: el recibo de compensación o la autofactura que le expidió la
 * empresa (o el nº de su factura), lo que se le pagó de compensación o IVA y de retención, si consta su firma y el
 * impreso. Las anuladas se ven, tachadas, pero no suman.
 */
export function ComprasAgricultor({ proveedorId, reagp }: Props) {
  const [compras, setCompras] = useState<CompraAgricultor[] | null>(null);
  const [total, setTotal] = useState(0);
  const [error, setError] = useState("");
  const [soloSinFirmar, setSoloSinFirmar] = useState(false);

  const cargar = useCallback(() => {
    setError("");
    const filtro = soloSinFirmar ? "&sinFirmar=true" : "";
    api.get<Pagina>(`/gastos/buscar?proveedorId=${proveedorId}&tamanoPagina=200${filtro}`)
      .then((p) => {
        setCompras(p.elementos ?? []);
        setTotal(p.total ?? 0);
      })
      .catch((e: Error) => setError(e.message));
  }, [proveedorId, soloSinFirmar]);
  useEffect(cargar, [cargar]);

  const sumas = useMemo(() => {
    const vivas = (compras ?? []).filter((c) => c.estado === "Registrado");
    return {
      base: vivas.reduce((a, c) => a + c.baseImponible, 0),
      cuota: vivas.reduce((a, c) => a + c.cuotaIva, 0),
      retencion: vivas.reduce((a, c) => a + c.retencionIrpf, 0),
      total: vivas.reduce((a, c) => a + c.total, 0),
    };
  }, [compras]);

  async function imprimir(c: CompraAgricultor) {
    try {
      await descargarDocumentoCompra(c);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo imprimir.");
    }
  }

  const etiquetaCuota = reagp ? "Compensación" : "IVA";
  return (
    <div>
      <div className="barra-compras">
        <button type="button" className={soloSinFirmar ? "btn small ghost" : "btn small secondary"} aria-pressed={soloSinFirmar} onClick={() => setSoloSinFirmar((v) => !v)}>
          {reagp ? "Solo recibos sin firmar" : "Solo autofacturas sin conformidad"}
        </button>
        {compras && <span className="muted">{total === 1 ? "1 compra" : `${total} compras`}{total > compras.length ? ` (${compras.length} últimas)` : ""}</span>}
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {compras === null && !error && <p className="muted">Cargando…</p>}
      {compras && compras.length === 0 && <p className="muted">{soloSinFirmar ? "Sin documentos pendientes de firma." : "Sin compras."}</p>}
      {compras && compras.length > 0 && (
        <table className="tabla-ficha">
          <thead>
            <tr>
              <th>Fecha</th>
              <th>Documento</th>
              <th>Concepto</th>
              <th className="num">{reagp ? "Precio" : "Base"}</th>
              <th className="num">{etiquetaCuota}</th>
              <th className="num">Retención</th>
              <th className="num">Total</th>
              <th>Firma</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {compras.map((c) => {
              const anulada = c.estado === "Anulado";
              return (
                <tr key={c.id} style={anulada ? { textDecoration: "line-through", opacity: 0.6 } : undefined}>
                  <td>{fecha(c.fecha)}</td>
                  <td className="mono" style={{ whiteSpace: "nowrap" }}><Enlace a={`/facturas-compra/${c.id}`}>{referenciaDocumento(c.documentoExpedido, c.numeroFacturaProveedor) || c.numeroCompleto || c.concepto}</Enlace></td>
                  <td>{c.concepto}</td>
                  <td className="num">{eur(c.baseImponible)}</td>
                  <td className="num" style={{ whiteSpace: "nowrap" }}>{eur(c.cuotaIva)} <span className="muted">({c.porcentajeIva}%)</span></td>
                  <td className="num">{c.retencionIrpf > 0 ? `−${eur(c.retencionIrpf)}` : "—"}</td>
                  <td className="num"><strong>{eur(c.total)}</strong></td>
                  <td>
                    {!c.documentoExpedido ? <span className="muted">Factura propia</span>
                      : anulada ? <span className="pill err">Anulada</span>
                      : c.firmadoEn ? <span className="pill ok">{fecha(c.firmadoEn)}</span>
                      : <span className="pill warn">{c.documentoExpedido === "Autofactura" ? "Sin conformidad" : "Sin firmar"}</span>}
                  </td>
                  <td>
                    {c.documentoExpedido && (
                      <button type="button" className="btn small secondary" onClick={() => imprimir(c)}>
                        Imprimir
                      </button>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
          <tfoot>
            <tr>
              <td colSpan={3}><strong>Total (sin anuladas)</strong></td>
              <td className="num"><strong>{eur(sumas.base)}</strong></td>
              <td className="num"><strong>{eur(sumas.cuota)}</strong></td>
              <td className="num"><strong>{sumas.retencion > 0 ? `−${eur(sumas.retencion)}` : "—"}</strong></td>
              <td className="num"><strong>{eur(sumas.total)}</strong></td>
              <td colSpan={2} />
            </tr>
          </tfoot>
        </table>
      )}
    </div>
  );
}
