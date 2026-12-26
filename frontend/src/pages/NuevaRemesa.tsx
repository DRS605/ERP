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
import { hoyIso, masDias } from "../lib/hoy";
import { rutaDeDocumento } from "../lib/operaciones";
import { redondear } from "../lib/redondeo";
import { claveVencimiento, delEsquema, motivoCorto, prepararRemesa, RUTA_REMESAS, sePuedeRemesar, vencimientosPreparados, type FormatoRemesa, type ModalidadRemesa, type VencimientoRemesable } from "../lib/remesas";
import { useToast } from "../lib/toast";

interface Generada { remesaId: string; fichero: string; nombreArchivo: string; omitidos: string[] }

/** Una remesa nueva: los vencimientos domiciliados que se incluyen, la cuenta de abono, el formato y la modalidad. Al generarla se descarga su fichero. */
export function NuevaRemesa({ onCerrar, onHecha }: { onCerrar: () => void; onHecha: (id: string) => void }) {
  const toast = useToast();
  const [vencimientos, setVencimientos] = useState<VencimientoRemesable[] | null>(null);
  const [formato, setFormato] = useState<FormatoRemesa>("SepaXml");
  const [modalidad, setModalidad] = useState<ModalidadRemesa>("Cobro");
  const [esquema, setEsquema] = useState("");
  const [suCuenta, setSuCuenta] = useState<string | null>(null);
  const [cargo, setCargo] = useState(masDias(hoyIso(), 3));
  const [hasta, setHasta] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(() => new Set(vencimientosPreparados()));
  const [todos, setTodos] = useState(false);
  const [error, setError] = useState("");
  const [cuentas, setCuentas] = useState<CuentaPropia[] | null>(null);
  useEffect(() => { api.get<CuentaPropia[]>("/tesoreria/cuentas-bancarias/opciones").then((l) => setCuentas(Array.isArray(l) ? l.filter((c) => c.activa) : [])).catch(() => setCuentas([])); }, []);
  const cuenta = suCuenta ?? cuentas?.find((c) => c.predeterminada)?.id ?? cuentas?.[0]?.id ?? "";
  const delFormato = formato === "SepaXml" ? esquema : "";

  const consulta = consultaDe({ formato, hasta, cuenta });
  useEffect(() => {
    // Hasta saber en qué cuenta se abona no se sabe qué clientes van en ella.
    if (cuentas === null) return undefined;
    let vigente = true;
    api.get<VencimientoRemesable[]>(`${RUTA_REMESAS}/vencimientos${consulta}`).then((l) => { if (vigente) { setVencimientos(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [cuentas, consulta]);

  const libre = useCallback((v: VencimientoRemesable) => sePuedeRemesar(v, delFormato), [delFormato]);
  const marcar = useCallback((claves: string[], marcado: boolean) => setElegidos((e) => marcarFilas(e, claves, marcado)), []);
  const incluidos = useMemo(() => (vencimientos ?? []).filter((v) => libre(v) && elegidos.has(claveVencimiento(v))), [vencimientos, elegidos, libre]);
  const total = redondear(incluidos.reduce((t, v) => t + v.pendiente, 0));
  // Los que no se pueden incluir solo se ven si se piden: lo normal es que la lista sean los remesables.
  const filas = useMemo(() => (vencimientos ?? []).filter((v) => todos || libre(v)), [vencimientos, todos, libre]);
  const ocultos = (vencimientos ?? []).filter((v) => !libre(v)).length;
  // De los que llegan elegidos de la cartera, los que no van en esta remesa.
  const fuera = useMemo(() => { const libres = new Set((vencimientos ?? []).filter(libre).map(claveVencimiento)); return vencimientos ? vencimientosPreparados().filter((c) => !libres.has(c)).length : 0; }, [vencimientos, libre]);

  const columnas = useMemo<Columna<VencimientoRemesable>[]>(() => {
    const claves = (l: VencimientoRemesable[]) => l.filter(libre).map(claveVencimiento);
    const situacion = (v: VencimientoRemesable) => (v.remesaNumero !== null ? `En la remesa ${v.remesaNumero}` : !v.domiciliable ? motivoCorto(v.motivo) : !delEsquema(v, delFormato) ? `Mandato ${v.esquema}` : "Remesable");
    const cobro = (v: VencimientoRemesable) => (formato === "SepaXml" ? v.mandatoReferencia : v.iban) ?? "";
    return [
      {
        clave: "marca", titulo: "", cabecera: (v) => <MarcaFilas claves={claves(v)} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" />,
        render: (v) => libre(v) && <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[claveVencimiento(v)]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Seleccionar ${v.referencia}${v.totalPlazos > 1 ? `, plazo ${v.numero}` : ""}`} /></span>,
      },
      { clave: "vence", titulo: "Vencimiento", valor: (v) => v.fechaVencimiento, render: (v) => fecha(v.fechaVencimiento) },
      { clave: "documento", titulo: "Documento", valor: (v) => v.referencia, render: (v) => {
        const r = rutaDeDocumento(v);
        return <>{r ? <Enlace a={r} className="mono entero">{v.referencia}</Enlace> : <span className="mono">{v.referencia}</span>}{v.totalPlazos > 1 && <span className="dato-menor">Plazo {v.numero} de {v.totalPlazos}</span>}</>;
      } },
      { clave: "plazo", titulo: "Plazo", soloExportar: true, valor: (v) => (v.totalPlazos > 1 ? `${v.numero}/${v.totalPlazos}` : ""), render: (v) => (v.totalPlazos > 1 ? `${v.numero}/${v.totalPlazos}` : "") },
      { clave: "cliente", titulo: "Cliente", minimo: 170, valor: (v) => v.clienteNombre, render: (v) => <>{v.clienteNombre}{v.bancoPropio && <span className="dato-menor">Cobro por {v.bancoPropio}</span>}</> },
      {
        clave: "mandato", titulo: formato === "SepaXml" ? "Mandato" : "Cuenta de cargo", valor: cobro,
        render: (v) => cobro(v) && <><span className="mono entero">{cobro(v)}</span>{formato === "SepaXml" && <span className="dato-menor">{[v.esquema, v.secuencia].filter(Boolean).join(" · ")}</span>}</>,
      },
      // Con solo los remesables a la vista, todas dirían lo mismo.
      { clave: "situacion", titulo: "Situación", filtro: "opciones", soloExportar: !todos, valor: situacion, render: (v) => <span className={`pill entero ${libre(v) ? "ok" : v.remesaNumero !== null ? "info" : "warn"}`} title={v.motivo ?? undefined}>{situacion(v)}</span> },
      { clave: "pendiente", titulo: "Importe", numerica: true, suma: (t) => eur(t), valor: (v) => v.pendiente, render: (v) => <strong>{eur(v.pendiente)}</strong> },
    ];
  }, [elegidos, marcar, libre, formato, delFormato, todos]);
  const tabla = useTabla(columnas, filas);

  async function generar() {
    if (incluidos.length === 0) throw new ErrorFicha("Selecciona al menos un vencimiento.", "vencimientos");
    const cuerpo = {
      vencimientos: incluidos.map((v) => ({ tipo: v.tipo, documentoId: v.documentoId, numero: v.numero })), fechaCobro: cargo || null, esquema: delFormato || null, cuentaBancariaId: cuenta || null, modalidad,
    };
    let g: Generada;
    if (formato === "SepaXml") {
      const d = await api.post<{ remesaId: string; ficheroXml: string; nombreArchivo: string; omitidas: string[] }>("/tesoreria/remesa", cuerpo);
      g = { remesaId: d.remesaId, fichero: d.ficheroXml, nombreArchivo: d.nombreArchivo, omitidos: d.omitidas ?? [] };
    } else {
      const d = await api.post<{ remesaId: string; fichero: string; nombreArchivo: string; omitidos: string[] }>("/tesoreria/cuaderno19", cuerpo);
      g = { remesaId: d.remesaId, fichero: d.fichero, nombreArchivo: d.nombreArchivo, omitidos: d.omitidos ?? [] };
    }
    if (!g.remesaId) throw new ErrorFicha(`Ningún vencimiento se puede remesar. ${g.omitidos.join(" ")}`, "vencimientos");
    guardarFichero(new Blob([g.fichero], { type: "application/octet-stream" }), g.nombreArchivo);
    if (g.omitidos.length > 0) toast(`Sin incluir: ${g.omitidos.join(" ")}`, "err");
    else toast("Remesa generada y fichero descargado.", "ok");
    prepararRemesa([]);
    onHecha(g.remesaId);
  }

  const contenido = (
    <>
      <div className="rejilla">
        <Campo etiqueta="Formato" id="re_formato">
          <select id="re_formato" value={formato} onChange={(e) => setFormato(e.target.value as FormatoRemesa)}><option value="SepaXml">SEPA (Cuaderno 19.14)</option><option value="Cuaderno19">Cuaderno 19 clásico</option></select>
        </Campo>
        <Campo etiqueta="Cuenta de abono" id="re_cuenta">
          <select id="re_cuenta" value={cuenta} onChange={(e) => setSuCuenta(e.target.value)}>
            {(cuentas ?? []).length === 0 && <option value="">Según datos de cobro de la empresa</option>}
            {(cuentas ?? []).map((c) => <option key={c.id} value={c.id}>{nombreCuenta(c)}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Modalidad" id="re_modalidad">
          <select id="re_modalidad" value={modalidad} onChange={(e) => setModalidad(e.target.value as ModalidadRemesa)}><option value="Cobro">Al cobro</option><option value="Descuento">Al descuento</option></select>
        </Campo>
        <Campo etiqueta="Primer día de cargo" id="re_cargo"><input id="re_cargo" type="date" value={cargo} onChange={(e) => setCargo(e.target.value)} /></Campo>
        {formato === "SepaXml" && (
          <Campo etiqueta="Esquema" id="re_esquema">
            <select id="re_esquema" value={esquema} onChange={(e) => setEsquema(e.target.value)}><option value="">Según mandato</option><option value="CORE">CORE, básico</option><option value="B2B">B2B, entre empresas</option></select>
          </Campo>
        )}
        <Campo etiqueta="Vencimiento hasta" id="re_hasta"><input id="re_hasta" type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></Campo>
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
          <DataTable tabla={tabla} nombres={["vencimiento", "vencimientos"]} claveFila={claveVencimiento} onFila={(v) => libre(v) && marcar([claveVencimiento(v)], !elegidos.has(claveVencimiento(v)))} vacio="Sin vencimientos domiciliados pendientes." />
        </div>
      )}
      <div className="totales-documento">
        <TotalDocumento etiqueta="Adeudos" valor={String(incluidos.length)} />
        <TotalDocumento etiqueta="Total de la remesa" valor={eur(total)} fuerte />
      </div>
    </>
  );
  return (
    <Ficha titulo="Nueva remesa de adeudos" textoGuardar="Generar remesa" onGuardar={generar} onCerrar={onCerrar} pestanas={[{ id: "vencimientos", titulo: "Vencimientos", contenido }]}
      subtitulo={incluidos.length > 0 ? <strong>{eur(total)}</strong> : undefined} />
  );
}
