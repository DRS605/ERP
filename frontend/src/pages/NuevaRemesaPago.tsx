import { useCallback, useEffect, useMemo, useState } from "react";
import { nombreCuenta, type CuentaPropia } from "../components/CobroDeFactura";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { TotalDocumento } from "../components/TotalDocumento";
import { api } from "../lib/cliente";
import { guardarFichero } from "../lib/deca";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { rutaDeDocumento } from "../lib/operaciones";
import { redondear } from "../lib/redondeo";
import { claveVencimiento } from "../lib/remesas";
import {
  cuantasTransferencias, motivoCortoPago, pagosPreparados, prepararRemesaPago, RUTA_REMESAS_PAGO, sePuedePagar, transferenciasPrevistas, type FormatoRemesaPago, type RemesaPago, type VencimientoPagable,
} from "../lib/remesasPago";
import { useToast } from "../lib/toast";

/** Una remesa de pagos nueva: los vencimientos que se incluyen, la cuenta de cargo y cómo la ejecuta el banco. Si no requiere aprobación, al generarla se descarga su fichero. */
export function NuevaRemesaPago({ onCerrar, onHecha }: { onCerrar: () => void; onHecha: (id: string) => void }) {
  const toast = useToast();
  const [vencimientos, setVencimientos] = useState<VencimientoPagable[] | null>(null);
  const [formato, setFormato] = useState<FormatoRemesaPago>("Transferencia");
  const [suCuenta, setSuCuenta] = useState<string | null>(null);
  // Sin fecha, el siguiente día laborable: lo decide el servidor.
  const [ejecucion, setEjecucion] = useState("");
  const [hasta, setHasta] = useState("");
  const [agrupar, setAgrupar] = useState(true);
  const [cargoUnico, setCargoUnico] = useState(true);
  const [inmediata, setInmediata] = useState(false);
  const [notas, setNotas] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(() => new Set(pagosPreparados()));
  const [todos, setTodos] = useState(false);
  const [error, setError] = useState("");
  const [cuentas, setCuentas] = useState<CuentaPropia[] | null>(null);
  useEffect(() => { api.get<CuentaPropia[]>("/tesoreria/cuentas-bancarias/opciones").then((l) => setCuentas(Array.isArray(l) ? l.filter((c) => c.activa) : [])).catch(() => setCuentas([])); }, []);
  const cuenta = suCuenta ?? cuentas?.find((c) => c.predeterminada)?.id ?? cuentas?.[0]?.id ?? "";

  const consulta = consultaDe({ formato, hasta, cuenta });
  useEffect(() => {
    // Hasta saber desde qué cuenta se paga no se sabe qué proveedores van en ella.
    if (cuentas === null) return undefined;
    let vigente = true;
    api.get<VencimientoPagable[]>(`${RUTA_REMESAS_PAGO}/vencimientos${consulta}`).then((l) => { if (vigente) { setVencimientos(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [cuentas, consulta]);

  const marcar = useCallback((claves: string[], marcado: boolean) => setElegidos((e) => marcarFilas(e, claves, marcado)), []);
  const incluidos = useMemo(() => (vencimientos ?? []).filter((v) => sePuedePagar(v) && elegidos.has(claveVencimiento(v))), [vencimientos, elegidos]);
  const total = redondear(incluidos.reduce((t, v) => t + v.pendiente, 0));
  const abonos = redondear(incluidos.reduce((t, v) => t + Math.min(0, v.pendiente), 0));
  // Los que no se pueden incluir solo se ven si se piden.
  const filas = useMemo(() => (vencimientos ?? []).filter((v) => todos || sePuedePagar(v)), [vencimientos, todos]);
  const ocultos = (vencimientos ?? []).filter((v) => !sePuedePagar(v)).length;
  // De los que llegan elegidos de la cartera, los que no van en esta remesa.
  const fuera = useMemo(() => { const libres = new Set((vencimientos ?? []).filter(sePuedePagar).map(claveVencimiento)); return vencimientos ? pagosPreparados().filter((c) => !libres.has(c)).length : 0; }, [vencimientos]);

  const columnas = useMemo<Columna<VencimientoPagable>[]>(() => {
    const claves = (l: VencimientoPagable[]) => l.filter(sePuedePagar).map(claveVencimiento);
    const situacion = (v: VencimientoPagable) => (sePuedePagar(v) ? "Remesable" : motivoCortoPago(v));
    return [
      {
        clave: "marca", titulo: "", cabecera: (v) => <MarcaFilas claves={claves(v)} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" />,
        render: (v) => sePuedePagar(v) && <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[claveVencimiento(v)]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${v.referencia}${v.totalPlazos > 1 ? `, plazo ${v.numero}` : ""}`} /></span>,
      },
      { clave: "vence", titulo: "Vencimiento", valor: (v) => v.fechaVencimiento, render: (v) => <span className={v.pendiente > 0 && v.fechaVencimiento < hoyIso() ? "mal" : undefined}>{fecha(v.fechaVencimiento)}</span> },
      { clave: "documento", titulo: "Documento", valor: (v) => v.referencia, render: (v) => {
        const r = rutaDeDocumento(v);
        return <>{r ? <Enlace a={r} className="mono entero">{v.referencia}</Enlace> : <span className="mono">{v.referencia}</span>}{v.pendiente < 0 ? <span className="dato-menor">Abono</span> : v.totalPlazos > 1 && <span className="dato-menor">Plazo {v.numero} de {v.totalPlazos}</span>}</>;
      } },
      { clave: "registro", titulo: "Registro", soloExportar: true, valor: (v) => v.registro ?? "", render: (v) => v.registro },
      { clave: "proveedor", titulo: "Proveedor", minimo: 170, valor: (v) => v.proveedorNombre, render: (v) => <>{v.proveedorNombre}{v.bancoPropio && <span className="dato-menor">Pago por {v.bancoPropio}</span>}</> },
      { clave: "iban", titulo: "Cuenta de abono", valor: (v) => v.iban ?? "", render: (v) => v.iban && <><span className="mono entero">{v.iban}</span>{v.titular && <span className="dato-menor">{v.titular}</span>}</> },
      // Con solo los remesables a la vista, todas dirían lo mismo.
      { clave: "situacion", titulo: "Situación", filtro: "opciones", soloExportar: !todos, valor: situacion, render: (v) => <span className={`pill entero ${sePuedePagar(v) ? "ok" : v.remesaNumero !== null ? "info" : v.bloqueado ? "err" : "warn"}`} title={v.motivo ?? undefined}>{situacion(v)}</span> },
      { clave: "pendiente", titulo: "Importe", numerica: true, suma: (t) => eur(t), valor: (v) => v.pendiente, render: (v) => <strong>{eur(v.pendiente)}</strong> },
    ];
  }, [elegidos, marcar, todos]);
  const tabla = useTabla(columnas, filas);

  async function generar() {
    if (!incluidos.some((v) => v.pendiente > 0)) throw new ErrorFicha("Selecciona al menos una factura.", "vencimientos");
    const g = await api.post<{ remesa: RemesaPago; omitidos: string[] }>(RUTA_REMESAS_PAGO, {
      formato, vencimientos: incluidos.map((v) => ({ tipo: v.tipo, documentoId: v.documentoId, numero: v.numero })), fecha: ejecucion || null, cuentaBancariaId: cuenta || null, agrupar, cargoUnico,
      inmediata: formato === "Transferencia" && inmediata, notas: notas.trim() || null,
    });
    const espera = g.remesa.situacion === "PendienteAprobacion";
    if (!espera) {
      const f = await api.get<{ nombreArchivo: string; contenido: string }>(`${RUTA_REMESAS_PAGO}/${g.remesa.id}/fichero`);
      guardarFichero(new Blob([f.contenido], { type: "application/octet-stream" }), f.nombreArchivo);
    }
    if (g.omitidos.length > 0) toast(`Sin incluir: ${g.omitidos.join(" ")}`, "err");
    else toast(espera ? "Remesa generada, pendiente de aprobación." : "Remesa generada y fichero descargado.", "ok");
    prepararRemesaPago([]);
    onHecha(g.remesa.id);
  }

  const contenido = (
    <>
      <div className="rejilla">
        <Campo etiqueta="Formato" id="rp_formato">
          <select id="rp_formato" value={formato} onChange={(e) => setFormato(e.target.value as FormatoRemesaPago)}><option value="Transferencia">Transferencias SEPA (Cuaderno 34.14)</option><option value="Confirming">Confirming</option></select>
        </Campo>
        <Campo etiqueta="Cuenta de cargo" id="rp_cuenta">
          <select id="rp_cuenta" value={cuenta} onChange={(e) => setSuCuenta(e.target.value)}>
            {(cuentas ?? []).length === 0 && <option value="">Según datos de cobro de la empresa</option>}
            {(cuentas ?? []).map((c) => <option key={c.id} value={c.id}>{nombreCuenta(c)}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Vencimiento hasta" id="rp_hasta"><input id="rp_hasta" type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></Campo>
        <Campo etiqueta={formato === "Confirming" ? "Pago desde" : "Fecha de ejecución"} id="rp_ejecucion"><input id="rp_ejecucion" type="date" min={hoyIso()} value={ejecucion} onChange={(e) => setEjecucion(e.target.value)} /></Campo>
        <Campo etiqueta="Transferencias" id="rp_agrupar">
          <select id="rp_agrupar" value={agrupar ? "proveedor" : "vencimiento"} onChange={(e) => setAgrupar(e.target.value === "proveedor")}><option value="proveedor">Una por proveedor</option><option value="vencimiento">Una por vencimiento</option></select>
        </Campo>
        <Campo etiqueta="Cargo en cuenta" id="rp_cargo">
          <select id="rp_cargo" value={cargoUnico ? "unico" : "cada"} onChange={(e) => setCargoUnico(e.target.value === "unico")}><option value="unico">Un cargo por el total</option><option value="cada">Un cargo por transferencia</option></select>
        </Campo>
        {formato === "Transferencia" && <label className="casilla campo-entero"><input type="checkbox" checked={inmediata} onChange={(e) => setInmediata(e.target.checked)} /> Transferencias inmediatas</label>}
      </div>
      <div className="cabecera-seccion">
        <h3 className="seccion-ficha">Vencimientos</h3>
        {(ocultos > 0 || todos) && <button type="button" className={`btn small ${todos ? "ghost" : "secondary"}`} aria-pressed={todos} onClick={() => setTodos((t) => !t)}>{todos ? "Solo los remesables" : `Ver los no remesables (${ocultos})`}</button>}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {fuera > 0 && <p className="aviso" role="note"><span>{fuera === 1 ? "1 de los vencimientos seleccionados no es remesable" : `${fuera} de los vencimientos seleccionados no son remesables`} con esta cuenta y este formato.</span></p>}
      {vencimientos === null && !error && <p className="muted">Cargando…</p>}
      {vencimientos && (
        <div className="tarjeta-lista">
          <DataTable tabla={tabla} nombres={["vencimiento", "vencimientos"]} claveFila={claveVencimiento} onFila={(v) => sePuedePagar(v) && marcar([claveVencimiento(v)], !elegidos.has(claveVencimiento(v)))} vacio="Sin vencimientos pendientes de pago." />
        </div>
      )}
      <div className="totales-documento">
        <TotalDocumento etiqueta={incluidos.length === 1 ? "1 vencimiento" : `${incluidos.length} vencimientos`} valor={eur(redondear(total - abonos))} />
        {abonos < 0 && <TotalDocumento etiqueta="Abonos" valor={eur(abonos)} />}
        <TotalDocumento etiqueta="Total de la remesa" valor={eur(total)} fuerte />
      </div>
    </>
  );
  const notasDeLaRemesa = <div className="rejilla"><Campo etiqueta="Notas" id="rp_notas" ancho={6}><textarea id="rp_notas" rows={4} maxLength={500} value={notas} onChange={(e) => setNotas(e.target.value)} /></Campo></div>;
  return (
    <Ficha titulo="Nueva remesa de pagos" textoGuardar="Generar remesa" onGuardar={generar} onCerrar={onCerrar}
      pestanas={[{ id: "vencimientos", titulo: "Vencimientos", contenido }, { id: "notas", titulo: "Notas", contenido: notasDeLaRemesa }]}
      subtitulo={incluidos.length > 0 ? <><strong>{eur(total)}</strong><span>· {cuantasTransferencias(transferenciasPrevistas(incluidos, agrupar), formato)}</span></> : undefined} />
  );
}
