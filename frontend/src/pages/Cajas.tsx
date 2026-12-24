import { useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { useCajas, type Caja } from "../lib/cajas";
import { api } from "../lib/cliente";
import { eur, fechaHora } from "../lib/format";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaCaja } from "./FichaCaja";

/** Las cajas del mostrador: de qué almacén venden, con qué series y si están abiertas. Cada una se abre a página completa (/cajas/{id}). */
export function Cajas() {
  const toast = useToast();
  const { cajas, leer } = useCajas();
  const [verBajas, setVerBajas] = useState(false);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(cajas, { cargar: (id) => api.get<Caja>(`/cajas/${id}`), alFallar: (m) => toast(m, "err") });
  const filas = useMemo(() => (cajas ?? []).filter((c) => verBajas || c.activa), [cajas, verBajas]);
  const bajas = (cajas ?? []).filter((c) => !c.activa).length;
  const siguiente = String((cajas ?? []).reduce((n, c) => Math.max(n, Number(c.codigo) || 0), 0) + 1).padStart(2, "0");

  const columnas: Columna<Caja>[] = [
    { clave: "codigo", titulo: "Código", valor: (c) => c.codigo, render: (c) => <span className="mono">{c.codigo}</span> },
    { clave: "nombre", titulo: "Caja", valor: (c) => c.nombre, render: (c) => <><strong>{c.nombre}</strong>{!c.activa && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "estado", titulo: "Ahora", filtro: "opciones", valor: (c) => (c.turno ? "Abierta" : "Cerrada"), render: (c) => (c.turno ? <><span className="pill ok">Abierta</span><span className="dato-menor">{c.turno.abiertoPor}, {fechaHora(c.turno.abiertoEn)}</span></> : <span className="pill">Cerrada</span>) },
    { clave: "almacen", titulo: "Almacén", filtro: "opciones", valor: (c) => c.almacen ?? "", render: (c) => c.almacen ?? "" },
    { clave: "series", titulo: "Series", valor: (c) => [c.serieTickets, c.serieFacturas].filter(Boolean).join(", "), render: (c) => <span className="mono">{[c.serieTickets, c.serieFacturas].filter(Boolean).join(", ")}</span> },
    { clave: "fondo", titulo: "Fondo", numerica: true, valor: (c) => c.fondoHabitual, render: (c) => eur(c.fondoHabitual) },
    { clave: "cierre", titulo: "Último cierre", valor: (c) => c.ultimoCierre ?? "", render: (c) => (c.ultimoCierre ? fechaHora(c.ultimoCierre) : "") },
  ];
  const tabla = useTabla(columnas, filas);

  return (
    <>
      <RutaFicha base="/cajas" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaCaja key={ficha.apertura} caja={ficha.registro} codigo={siguiente} pestana={ficha.consulta.get("pestana") ?? undefined} onCerrar={cerrar} onCambio={() => void leer()}
            onGuardado={(mensaje) => { cerrar(); toast(mensaje, "ok"); void leer(); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Cajas</h1>
            <div className="acciones-lista">
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>{verBajas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{bajas}</span></button>
              )}
              {sesion.tienePermiso("caja.gestionar") && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva caja</button>}
            </div>
          </div>
          {cajas === null && <p className="muted">Cargando…</p>}
          {cajas && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["caja", "cajas"]} exportarComo="cajas" claveFila={(c) => c.id} onFila={(c) => abrir(c)}
                vacio="No hay cajas. Sin ellas se vende igual en el mostrador, pero no se abre ni se cierra contando el dinero." />
            </div>
          )}
        </div>
      )}
    </>
  );
}
