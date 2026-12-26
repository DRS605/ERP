import { useCallback, useEffect, useMemo, useState } from "react";
import { useCuentasPropias } from "../components/CobroDeFactura";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { RechazosDelBanco } from "../components/DialogosRemesaPago";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { consultaRemesasPago, filtrosRemesasPago, gestionaPagos, nombreFormatoPago, prepararRemesaPago, RUTA_REMESAS_PAGO, situacionRemesaPago, type FiltrosRemesasPago, type RemesaPago } from "../lib/remesasPago";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { FichaRemesaPago } from "./FichaRemesaPago";
import { NuevaRemesaPago } from "./NuevaRemesaPago";

/** Las remesas de pagos a proveedores. Cada una se abre a página completa (/remesas-pago/{id}). */
export function RemesasPago() {
  const toast = useToast();
  const [f, setFiltros] = useState<FiltrosRemesasPago>(filtrosRemesasPago);
  const [remesas, setRemesas] = useState<RemesaPago[] | null>(null);
  const [error, setError] = useState("");
  const [leyendo, setLeyendo] = useState(false);
  const cuentas = useCuentasPropias(true);
  const [puede, ve] = [gestionaPagos(), consultaRemesasPago()];
  const poner = (cambio: Partial<FiltrosRemesasPago>) => setFiltros((x) => ({ ...x, ...cambio }));

  const filtro = consultaDe({ ...f, texto: f.texto.trim() });
  const cargar = useCallback(() => {
    if (!ve) return undefined;
    let vigente = true;
    api.get<RemesaPago[]>(`${RUTA_REMESAS_PAGO}${filtro}`).then((l) => { if (vigente) { setRemesas(Array.isArray(l) ? l : []); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [filtro, ve]);
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, f.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(remesas, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });

  const columnas = useMemo<Columna<RemesaPago>[]>(() => {
    const cargo = (r: RemesaPago) => (r.primerCargo && r.ultimoCargo && r.primerCargo !== r.ultimoCargo ? `${fecha(r.primerCargo)} – ${fecha(r.ultimoCargo)}` : fecha(r.primerCargo ?? r.fechaEjecucion));
    const anulada = (r: RemesaPago) => r.situacion === "Anulada";
    return [
      { clave: "numero", titulo: "Número", valor: (r) => r.numero, render: (r) => <strong className="mono">{r.numero}</strong> },
      { clave: "fecha", titulo: "Fecha", valor: (r) => r.creadoEn, render: (r) => fecha(r.creadoEn) },
      { clave: "cargo", titulo: "Cargo", valor: (r) => r.primerCargo ?? r.fechaEjecucion, render: (r) => <span className="entero">{cargo(r)}</span> },
      { clave: "cuenta", titulo: "Cuenta de cargo", filtro: "opciones", valor: (r) => r.cuenta ?? r.ibanCargo, render: (r) => r.cuenta ?? <span className="mono entero">{r.ibanCargo}</span> },
      { clave: "formato", titulo: "Formato", filtro: "opciones", valor: (r) => nombreFormatoPago(r.formato), render: (r) => nombreFormatoPago(r.formato) },
      { clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (r) => situacionRemesaPago(r.situacion).nombre, render: (r) => { const s = situacionRemesaPago(r.situacion); return <span className={`pill entero ${s.clase}`}>{s.nombre}</span>; } },
      { clave: "transferencias", titulo: "Pagos", numerica: true, valor: (r) => r.transferencias, render: (r) => r.transferencias },
      // Lo anulado no suma.
      { clave: "nominal", titulo: "Importe", numerica: true, suma: (t) => eur(t), valor: (r) => (anulada(r) ? 0 : r.nominal), render: (r) => (anulada(r) ? <s className="muted">{eur(r.nominal)}</s> : <strong>{eur(r.nominal)}</strong>) },
      { clave: "rechazado", titulo: "Rechazado", numerica: true, suma: (t) => eur(t), valor: (r) => r.rechazado, render: (r) => (r.rechazado > 0 ? <span className="mal">{eur(r.rechazado)}</span> : "") },
      { clave: "pendiente", titulo: "Por pagar", numerica: true, suma: (t) => eur(t), valor: (r) => (anulada(r) ? 0 : r.porPagar), render: (r) => (!anulada(r) && r.porPagar > 0 ? eur(r.porPagar) : "") },
    ];
  }, []);
  const filas = useMemo(() => remesas ?? [], [remesas]);
  const tabla = useTabla(columnas, filas);

  if (!ve) return <div><h1>Remesas de pago</h1><p className="aviso" role="note">No tienes permiso para consultar las remesas de pago.</p></div>;
  return (
    <>
      <RutaFicha base="/remesas-pago" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaRemesaPago key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha && puede ? (
        <FichaEnPagina><NuevaRemesaPago key={ficha.apertura} onCerrar={cerrar} onHecha={(id) => { cargar(); abrir({ id }); }} /></FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Remesas de pago</h1>
            {puede && (
              <div className="acciones-lista">
                <button type="button" className="btn small secondary" onClick={() => setLeyendo(true)}>Importar rechazos</button>
                <button type="button" className="btn small" onClick={() => { prepararRemesaPago([]); abrir(null); }}>+ Nueva remesa</button>
              </div>
            )}
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar remesas de pago" placeholder="Buscar" value={f.texto} onChange={(e) => poner({ texto: e.target.value })} />
            {cuentas.length > 0 && (
              <select aria-label="Cuenta de cargo" value={f.cuenta} onChange={(e) => poner({ cuenta: e.target.value })}>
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
              <DataTable tabla={tabla} nombres={["remesa", "remesas"]} exportarComo="remesas-pago" claveFila={(r) => r.id} onFila={(r) => abrir({ id: r.id })} vacio="Sin remesas en ese periodo." />
            </div>
          )}
        </div>
      )}
      {leyendo && <RechazosDelBanco onCerrar={() => setLeyendo(false)} onHecho={(n) => { setLeyendo(false); toast(n === 1 ? "1 rechazo registrado." : `${n} rechazos registrados.`, "ok"); cargar(); }} />}
    </>
  );
}
