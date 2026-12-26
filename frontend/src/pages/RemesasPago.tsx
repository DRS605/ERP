import { useCallback, useEffect, useMemo, useState } from "react";
import { nombreCuenta, type CuentaPropia } from "../components/CobroDeFactura";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { api } from "../lib/cliente";
import { guardarFichero } from "../lib/deca";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { redondear } from "../lib/redondeo";
import { pagableEn, situacionPago, type FormatoPago, type GastoPagable } from "../lib/remesasPago";
import { useToast } from "../lib/toast";

interface Fichero { fichero: string; nombreArchivo: string; numero: number; total: number; omitidos: string[]; ibanCargo?: string | null }

/** Los pagos a proveedores por fichero: transferencias SEPA o confirming. */
export function RemesasPago() {
  const toast = useToast();
  const [cuentas, setCuentas] = useState<CuentaPropia[] | null>(null);
  const [suCuenta, setSuCuenta] = useState<string | null>(null);
  const [formato, setFormato] = useState<FormatoPago>("transferencia");
  const [dia, setDia] = useState(hoyIso());
  const [hasta, setHasta] = useState("");
  const [gastos, setGastos] = useState<GastoPagable[] | null>(null);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [resultado, setResultado] = useState<Fichero | null>(null);
  const [error, setError] = useState("");
  const [generando, setGenerando] = useState(false);
  useEffect(() => { api.get<CuentaPropia[]>("/tesoreria/cuentas-bancarias/opciones").then((l) => setCuentas(Array.isArray(l) ? l.filter((c) => c.activa) : [])).catch(() => setCuentas([])); }, []);
  const cuenta = suCuenta ?? cuentas?.find((c) => c.predeterminada)?.id ?? cuentas?.[0]?.id ?? "";

  const consulta = consultaDe({ cuenta, hasta });
  const cargar = useCallback(() => {
    // Hasta saber desde qué cuenta se paga no se puede decir qué es pagable.
    if (cuentas === null) return undefined;
    let vigente = true;
    api.get<GastoPagable[]>(`/tesoreria/pagos/pendientes${consulta}`).then((l) => { if (vigente) { setGastos(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [cuentas, consulta]);
  useEffect(() => cargar(), [cargar]);

  const marcar = useCallback((claves: string[], marcado: boolean) => setElegidos((e) => marcarFilas(e, claves, marcado)), []);
  const filas = useMemo(() => gastos ?? [], [gastos]);
  const incluidos = useMemo(() => filas.filter((g) => pagableEn(g, formato) && elegidos.has(g.gastoId)), [filas, formato, elegidos]);
  const total = redondear(incluidos.reduce((t, g) => t + g.pendiente, 0));
  const columnas = useMemo<Columna<GastoPagable>[]>(() => {
    const claves = (l: GastoPagable[]) => l.filter((g) => pagableEn(g, formato)).map((g) => g.gastoId);
    return [
      {
        clave: "marca", titulo: "", cabecera: (v) => <MarcaFilas claves={claves(v)} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" />,
        render: (g) => pagableEn(g, formato) && <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[g.gastoId]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${g.concepto}`} /></span>,
      },
      { clave: "vence", titulo: "Vencimiento", valor: (g) => g.vence, render: (g) => <>{fecha(g.vence)}{g.totalPlazos > 1 && <span className="dato-menor">{g.plazosPendientes} de {g.totalPlazos} plazos</span>}</> },
      {
        clave: "factura", titulo: "Factura", valor: (g) => g.numeroFacturaProveedor ?? g.concepto,
        render: (g) => <><Enlace a={`/facturas-compra/${g.gastoId}`} className="entero">{g.numeroFacturaProveedor ?? g.concepto}</Enlace>{g.numeroFacturaProveedor && <span className="dato-menor una-linea">{g.concepto}</span>}</>,
      },
      { clave: "proveedor", titulo: "Proveedor", minimo: 170, valor: (g) => g.proveedorNombre, render: (g) => <>{g.proveedorNombre}{g.bancoPago && <span className="dato-menor">Pago por {g.bancoPago}</span>}</> },
      { clave: "iban", titulo: "Cuenta del proveedor", valor: (g) => g.iban ?? "", render: (g) => g.iban && <span className="mono entero" title={g.titular ?? undefined}>{g.iban}</span> },
      { clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (g) => situacionPago(g, formato).texto, render: (g) => { const s = situacionPago(g, formato); return <span className={`pill entero ${s.clase}`} title={s.motivo}>{s.texto}</span>; } },
      { clave: "pendiente", titulo: "Importe", numerica: true, suma: (t) => eur(t), valor: (g) => g.pendiente, render: (g) => <strong>{eur(g.pendiente)}</strong> },
    ];
  }, [formato, elegidos, marcar]);
  const tabla = useTabla(columnas, filas);

  const descargar = (f: Fichero) => guardarFichero(new Blob([f.fichero], { type: "application/octet-stream" }), f.nombreArchivo);
  async function generar() {
    setGenerando(true); setError("");
    const cuerpo = { gastoIds: incluidos.map((g) => g.gastoId), fechaPago: dia || null, cuentaBancariaId: cuenta || null };
    try {
      const d = await api.post<Omit<Fichero, "numero"> & { numeroPagos?: number; numeroRegistros?: number }>(formato === "transferencia" ? "/tesoreria/transferencias" : "/tesoreria/confirming", cuerpo);
      const f: Fichero = { ...d, numero: d.numeroPagos ?? d.numeroRegistros ?? 0, omitidos: d.omitidos ?? [] };
      setResultado(f);
      setElegidos(new Set());
      if (f.numero > 0) { descargar(f); toast("Fichero generado.", "ok"); }
      cargar();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo generar el fichero.");
    } finally {
      setGenerando(false);
    }
  }

  return (
    <div>
      <div className="cabecera-lista"><h1>Remesas de pago</h1></div>
      <div className="acciones-lista filtros-lista">
        <select aria-label="Formato" value={formato} onChange={(e) => setFormato(e.target.value as FormatoPago)}><option value="transferencia">Transferencias SEPA (Cuaderno 34)</option><option value="confirming">Confirming (Cuaderno 68)</option></select>
        <select aria-label="Cuenta de cargo" value={cuenta} onChange={(e) => setSuCuenta(e.target.value)}>
          {(cuentas ?? []).length === 0 && <option value="">Según datos de cobro de la empresa</option>}
          {(cuentas ?? []).map((c) => <option key={c.id} value={c.id}>{nombreCuenta(c)}</option>)}
        </select>
        <label className="entre-fechas">Fecha de pago <input type="date" value={dia} onChange={(e) => setDia(e.target.value)} /></label>
        <label className="entre-fechas">Vencimiento hasta <input type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></label>
      </div>
      {incluidos.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con las facturas seleccionadas">
          <strong>{incluidos.length} {incluidos.length === 1 ? "seleccionada" : "seleccionadas"} · {eur(total)}</strong>
          <button type="button" className="btn small" disabled={generando} onClick={() => void generar()}>Generar fichero</button>
          <button type="button" className="btn small ghost" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
        </div>
      )}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {resultado && (
        <div className="tarjeta-suelta" role="status">
          <p><strong className="mono">{resultado.nombreArchivo}</strong> · {resultado.numero} {resultado.numero === 1 ? "pago" : "pagos"} · {eur(resultado.total)}{resultado.ibanCargo && <> · cargo en <span className="mono">{resultado.ibanCargo}</span></>}</p>
          {resultado.omitidos.length > 0 && <ul>{resultado.omitidos.map((o) => <li key={o}>{o}</li>)}</ul>}
          {resultado.numero > 0 && <button type="button" className="btn small secondary" onClick={() => descargar(resultado)}>Descargar de nuevo</button>}
        </div>
      )}
      {gastos === null && !error && <p className="muted">Cargando…</p>}
      {gastos && (
        <div className="tarjeta-lista">
          <DataTable tabla={tabla} nombres={["factura", "facturas"]} exportarComo="pagos-pendientes" claveFila={(g) => g.gastoId} onFila={(g) => pagableEn(g, formato) && marcar([g.gastoId], !elegidos.has(g.gastoId))} vacio="Sin facturas pendientes de pago." />
        </div>
      )}
    </div>
  );
}
