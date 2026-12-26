import { useCallback, useEffect, useMemo, useState } from "react";
import { useCuentasPropias } from "../components/CobroDeFactura";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DevolucionesDelBanco } from "../components/DialogosRemesa";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { consultaRemesas, filtrosRemesas, gestionaRemesas, nombreFormato, nombreModalidad, prepararRemesa, RUTA_REMESAS, situacionRemesa, type FiltrosRemesas, type Remesa } from "../lib/remesas";
import { RutaFicha, useConsulta, useFichaDeLista } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { FichaRemesa } from "./FichaRemesa";
import { NuevaRemesa } from "./NuevaRemesa";

/** Las remesas de adeudos a clientes. Cada una se abre a página completa (/remesas/{id}). */
export function Remesas() {
  const toast = useToast();
  const consulta = useConsulta();
  const [f, setFiltros] = useState<FiltrosRemesas>(filtrosRemesas);
  const [remesas, setRemesas] = useState<Remesa[] | null>(null);
  const [error, setError] = useState("");
  const [leyendo, setLeyendo] = useState(false);
  const cuentas = useCuentasPropias(true);
  const [puede, ve] = [gestionaRemesas(), consultaRemesas()];
  const poner = (cambio: Partial<FiltrosRemesas>) => setFiltros((x) => ({ ...x, ...cambio }));

  const filtro = consultaDe({ ...f, texto: f.texto.trim() });
  const cargar = useCallback(() => {
    if (!ve) return undefined;
    let vigente = true;
    api.get<Remesa[]>(`${RUTA_REMESAS}${filtro}`).then((l) => { if (vigente) { setRemesas(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [filtro, ve]);
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, f.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(remesas, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  // La dirección que tenían los enlaces de las facturas.
  const pedida = consulta.get("remesa");
  useEffect(() => {
    if (pedida) abrir({ id: pedida });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pedida]);

  const columnas = useMemo<Columna<Remesa>[]>(() => {
    const cargo = (r: Remesa) => (r.fechaCargo && r.ultimoCargo && r.fechaCargo !== r.ultimoCargo ? `${fecha(r.fechaCargo)} – ${fecha(r.ultimoCargo)}` : r.fechaCargo ? fecha(r.fechaCargo) : "");
    return [
      { clave: "numero", titulo: "Número", valor: (r) => r.numero, render: (r) => <strong className="mono">{r.numero}</strong> },
      { clave: "fecha", titulo: "Fecha", valor: (r) => r.creadoEn, render: (r) => fecha(r.creadoEn) },
      { clave: "cargo", titulo: "Cargo", valor: (r) => r.fechaCargo ?? "", render: (r) => <span className="entero">{cargo(r)}</span> },
      { clave: "cuenta", titulo: "Cuenta de abono", filtro: "opciones", valor: (r) => r.cuenta ?? "", render: (r) => r.cuenta },
      { clave: "modalidad", titulo: "Modalidad", filtro: "opciones", valor: (r) => nombreModalidad(r.modalidad), render: (r) => <><span className="entero">{nombreModalidad(r.modalidad)}</span><span className="dato-menor entero">{nombreFormato(r)}</span></> },
      { clave: "formato", titulo: "Formato", soloExportar: true, valor: nombreFormato, render: nombreFormato },
      { clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (r) => situacionRemesa(r.situacion).nombre, render: (r) => { const s = situacionRemesa(r.situacion); return <span className={`pill entero ${s.clase}`}>{s.nombre}</span>; } },
      { clave: "adeudos", titulo: "Adeudos", numerica: true, valor: (r) => r.numeroAdeudos + r.devueltos, render: (r) => r.numeroAdeudos + r.devueltos },
      // Lo anulado no suma.
      { clave: "nominal", titulo: "Nominal", numerica: true, suma: (t) => eur(t), valor: (r) => (r.situacion === "Anulada" ? 0 : r.nominal), render: (r) => (r.situacion === "Anulada" ? <s className="muted">{eur(r.nominal)}</s> : <strong>{eur(r.nominal)}</strong>) },
      { clave: "devuelto", titulo: "Devuelto", numerica: true, suma: (t) => eur(t), valor: (r) => r.devuelto, render: (r) => (r.devuelto > 0 ? <span className="mal">{eur(r.devuelto)}</span> : "") },
      { clave: "pendiente", titulo: "Por cobrar", numerica: true, suma: (t) => eur(t), valor: (r) => (r.situacion === "Anulada" ? 0 : r.porCobrar), render: (r) => (r.situacion !== "Anulada" && r.porCobrar > 0 ? eur(r.porCobrar) : "") },
    ];
  }, []);
  const filas = useMemo(() => remesas ?? [], [remesas]);
  const tabla = useTabla(columnas, filas);

  if (!ve) return <div><h1>Remesas de adeudos</h1><p className="aviso" role="note">No tienes permiso para consultar las remesas.</p></div>;
  return (
    <>
      <RutaFicha base="/remesas" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaRemesa key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha && puede ? (
        <FichaEnPagina><NuevaRemesa key={ficha.apertura} onCerrar={cerrar} onHecha={(id) => { cargar(); abrir({ id }); }} /></FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Remesas de adeudos</h1>
            {puede && (
              <div className="acciones-lista">
                <button type="button" className="btn small secondary" onClick={() => setLeyendo(true)}>Importar devoluciones</button>
                <button type="button" className="btn small" onClick={() => { prepararRemesa([]); abrir(null); }}>+ Nueva remesa</button>
              </div>
            )}
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar remesas" placeholder="Buscar" value={f.texto} onChange={(e) => poner({ texto: e.target.value })} />
            {cuentas.length > 0 && (
              <select aria-label="Cuenta de abono" value={f.cuenta} onChange={(e) => poner({ cuenta: e.target.value })}>
                <option value="">Todas las cuentas</option>
                {cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={f.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={f.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {remesas === null && !error && <p className="muted">Cargando…</p>}
          {remesas && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["remesa", "remesas"]} exportarComo="remesas-adeudos" claveFila={(r) => r.id} onFila={(r) => abrir({ id: r.id })} vacio="Sin remesas en ese periodo." />
            </div>
          )}
        </div>
      )}
      {leyendo && <DevolucionesDelBanco onCerrar={() => setLeyendo(false)} onHecho={(n) => { setLeyendo(false); toast(n === 1 ? "1 devolución registrada." : `${n} devoluciones registradas.`, "ok"); cargar(); }} />}
    </>
  );
}
