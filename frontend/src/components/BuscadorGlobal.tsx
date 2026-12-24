// Ir a… (Ctrl K): salta a cualquier pantalla, crea un registro o abre la ficha de un cliente, proveedor,
// acreedor o comercial escribiendo parte de su nombre, código o NIF. Todo con el teclado.
import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { useNavigate } from "react-router-dom";
import { usePestanasTrabajo } from "./PestanasTrabajo";
import { api } from "../lib/cliente";
import { normalizar, PANTALLAS } from "../lib/navegacion";
import { Icono } from "./Icono";

interface Resultado {
  clave: string;
  grupo: string;
  titulo: string;
  detalle?: string;
  destino: string;
}

interface Tercero {
  id: string;
  codigo?: string | null;
  nombre: string;
  nifFiscal?: string | null;
  nifIva?: string | null;
  nif?: string | null;
  esAcreedor?: boolean;
  activo?: boolean;
}

const CREAR: Resultado[] = [
  { clave: "n-cli", grupo: "Crear", titulo: "Nuevo cliente", destino: "/clientes/nuevo" },
  { clave: "n-pro", grupo: "Crear", titulo: "Nuevo proveedor", destino: "/proveedores/nuevo" },
  { clave: "n-acr", grupo: "Crear", titulo: "Nuevo acreedor", destino: "/acreedores/nuevo" },
  { clave: "n-com", grupo: "Crear", titulo: "Nuevo comercial", destino: "/comerciales/nuevo" },
  { clave: "n-fp", grupo: "Crear", titulo: "Nueva forma de pago", destino: "/formas-pago/nuevo" },
  { clave: "n-agr", grupo: "Crear", titulo: "Nuevo agricultor", destino: "/agricultores/nuevo" },
];

const MAXIMO_POR_GRUPO = 6;

export function BuscadorGlobal({ onCerrar }: { onCerrar: () => void }) {
  const navegar = useNavigate();
  // Una pantalla ya abierta en una pestaña se recupera tal como se dejó.
  const destinoDe = usePestanasTrabajo()?.destinoDe ?? ((a: string) => a);
  const [texto, setTexto] = useState("");
  const [marcado, setMarcado] = useState(0);
  const [registros, setRegistros] = useState<Resultado[]>([]);
  const entrada = useRef<HTMLInputElement>(null);

  useEffect(() => {
    entrada.current?.focus();
    let vigente = true;
    const fichas = (lista: Tercero[] | null | undefined, grupo: string, base: (t: Tercero) => string): Resultado[] =>
      (lista ?? []).map((t) => ({
        clave: `${grupo}-${t.id}`,
        grupo,
        titulo: t.nombre,
        detalle: [t.codigo, t.nifFiscal ?? t.nifIva ?? t.nif, t.activo === false ? "de baja" : null].filter(Boolean).join(" · "),
        destino: `${base(t)}/${t.id}`,
      }));
    Promise.all([
      api.get<Tercero[]>("/clientes").catch(() => []),
      api.get<Tercero[]>("/proveedores").catch(() => []),
      api.get<Tercero[]>("/comerciales").catch(() => []),
    ]).then(([clientes, proveedores, comerciales]) => {
      if (!vigente) return;
      setRegistros([
        ...fichas(clientes, "Clientes", () => "/clientes"),
        ...fichas(proveedores, "Proveedores y acreedores", (t) => (t.esAcreedor ? "/acreedores" : "/proveedores")),
        ...fichas(comerciales, "Comerciales", () => "/comerciales"),
      ]);
    });
    return () => {
      vigente = false;
    };
  }, []);

  const resultados = useMemo(() => {
    const q = normalizar(texto.trim());
    const encaja = (r: Resultado) => !q || normalizar(`${r.titulo} ${r.detalle ?? ""}`).includes(q);
    const pantallas: Resultado[] = PANTALLAS.map((p) => ({ clave: `p-${p.a}`, grupo: "Ir a", titulo: p.etiqueta, detalle: p.area, destino: p.a }));
    const grupos = [pantallas, CREAR, q ? registros : []];
    return grupos.flatMap((g) => {
      const vistos = g.filter(encaja);
      // Sin texto, solo una muestra de pantallas y lo que se puede crear.
      return vistos.slice(0, q ? MAXIMO_POR_GRUPO * (g === registros ? 2 : 1) : MAXIMO_POR_GRUPO);
    });
  }, [texto, registros]);

  useEffect(() => setMarcado(0), [texto]);

  function ir(r: Resultado | undefined) {
    if (!r) return;
    onCerrar();
    navegar(destinoDe(r.destino));
  }

  function teclas(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === "ArrowDown") {
      e.preventDefault();
      setMarcado((i) => Math.min(i + 1, resultados.length - 1));
    } else if (e.key === "ArrowUp") {
      e.preventDefault();
      setMarcado((i) => Math.max(i - 1, 0));
    } else if (e.key === "Enter") {
      e.preventDefault();
      ir(resultados[marcado]);
    } else if (e.key === "Escape") {
      e.preventDefault();
      onCerrar();
    }
  }

  let grupoAnterior = "";
  return (
    <div className="buscador-fondo" onMouseDown={(e) => e.target === e.currentTarget && onCerrar()}>
      <div className="buscador-global" role="dialog" aria-modal="true" aria-label="Ir a">
        <div className="buscador-entrada">
          <Icono nombre="buscar" tam={16} />
          <input
            ref={entrada}
            role="combobox"
            aria-expanded="true"
            aria-controls="buscador-resultados"
            aria-activedescendant={resultados[marcado] ? `bg-${resultados[marcado].clave}` : undefined}
            aria-label="Ir a"
            placeholder="Buscar"
            value={texto}
            onChange={(e) => setTexto(e.target.value)}
            onKeyDown={teclas}
          />
          <kbd>Esc</kbd>
        </div>
        <ul id="buscador-resultados" role="listbox" aria-label="Resultados">
          {resultados.length === 0 && <li className="sin-resultados">Sin resultados para «{texto}».</li>}
          {resultados.map((r, i) => {
            const cabecera = r.grupo !== grupoAnterior ? r.grupo : null;
            grupoAnterior = r.grupo;
            return [
              cabecera && (
                <li key={`g-${cabecera}`} className="grupo" role="presentation">
                  {cabecera}
                </li>
              ),
              <li
                key={r.clave}
                id={`bg-${r.clave}`}
                role="option"
                aria-selected={i === marcado}
                className={i === marcado ? "marcado" : undefined}
                onMouseEnter={() => setMarcado(i)}
                onMouseDown={(e) => {
                  e.preventDefault();
                  ir(r);
                }}
              >
                <span>{r.titulo}</span>
                {r.detalle && <span className="detalle">{r.detalle}</span>}
              </li>,
            ];
          })}
        </ul>
      </div>
    </div>
  );
}
