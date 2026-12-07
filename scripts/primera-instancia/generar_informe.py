#!/usr/bin/env python3
"""Genera Word editable y HTML imprimible desde el informe y las figuras locales."""
from pathlib import Path
import re
import markdown
from docx import Document
from docx.shared import Inches, Pt, Cm, RGBColor
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

RAIZ=Path(__file__).resolve().parents[2]
CARPETA=RAIZ/'docs/primera-instancia/entrega'

def texto_linea(parrafo,texto):
    # Word conserva etiquetas legibles y las URL explícitas de bibliografía.
    texto=re.sub(r'\[([^]]+)\]\(([^)]+)\)',lambda m:m[1]+' ('+m[2]+')',texto)
    partes=re.split(r'(\*\*.*?\*\*|`[^`]+`)',texto)
    for parte in partes:
        r=parrafo.add_run(parte[2:-2] if parte.startswith('**') else parte[1:-1] if parte.startswith('`') else parte)
        if parte.startswith('**'):r.bold=True
        if parte.startswith('`'):r.font.name='Consolas';r.font.size=Pt(9)

def main():
    fuente=(CARPETA/'INFORME.md').read_text()
    doc=Document();sec=doc.sections[0];sec.top_margin=Cm(2);sec.bottom_margin=Cm(2);sec.left_margin=Cm(2);sec.right_margin=Cm(2)
    for nombre in ['Normal','Body Text']:
        doc.styles[nombre].font.name='Calibri';doc.styles[nombre].font.size=Pt(11)
    for nombre in ['Title','Heading 1','Heading 2','Heading 3']:
        doc.styles[nombre].font.color.rgb=RGBColor.from_string('6D28D9')
    doc.core_properties.title='Informe Primera Instancia AutoTaller Pro';doc.core_properties.author='Grupo 1'
    pie=sec.footer.paragraphs[0];pie.alignment=2
    pie.add_run('AutoTaller Pro · Grupo 1 · ')
    campo=OxmlElement('w:fldSimple');campo.set(qn('w:instr'),'PAGE');pie._p.append(campo)
    lineas=fuente.splitlines();i=0
    while i<len(lineas):
        linea=lineas[i].strip()
        if not linea:i+=1;continue
        if linea.startswith('|'):
            filas=[]
            while i<len(lineas) and lineas[i].strip().startswith('|'):
                c=[x.strip() for x in lineas[i].strip().strip('|').split('|')]
                if not all(re.fullmatch(r':?-+:?',x or ' ') for x in c):filas.append(c)
                i+=1
            tabla=doc.add_table(rows=0,cols=len(filas[0]));tabla.style='Light Shading Accent 1'
            for n,fila in enumerate(filas):
                celdas=tabla.add_row().cells
                for c,t in zip(celdas,fila):texto_linea(c.paragraphs[0],t)
                if n==0:
                    prop=tabla.rows[-1]._tr.get_or_add_trPr();h=OxmlElement('w:tblHeader');prop.append(h)
            continue
        img=re.fullmatch(r'!\[([^]]*)\]\(([^)]+)\)',linea)
        if img:
            archivo=CARPETA/img[2]
            if not archivo.exists():raise FileNotFoundError(archivo)
            # Ajustar tanto ancho como alto para evitar páginas vacías por figuras muy altas.
            from docx.image.image import Image
            imagen=Image.from_file(str(archivo));maxancho=6.55;maxalto=8.0
            ancho=min(maxancho,maxalto*imagen.px_width/imagen.px_height)
            p=doc.add_paragraph();p.alignment=1;p.add_run().add_picture(str(archivo),width=Inches(ancho))
            p=doc.add_paragraph(img[1],style='Caption');p.alignment=1
            i+=1;continue
        h=re.match(r'^(#{1,3}) (.+)',linea)
        if h:
            if h[1]=='#':doc.add_heading(h[2],0)
            else:
                if h[2].startswith('1 Introducción'):doc.add_page_break()
                doc.add_heading(h[2],len(h[1])-1)
            i+=1;continue
        if linea.startswith('- '):texto_linea(doc.add_paragraph(style='List Bullet'),linea[2:]);i+=1;continue
        parrafo=doc.add_paragraph();texto_linea(parrafo,linea);i+=1
    doc.save(CARPETA/'Informe_Primera_Instancia_AutoTallerPro.docx')
    cuerpo=markdown.markdown(fuente,extensions=['tables','fenced_code'])
    cuerpo=re.sub(r'src="diagramas/([^"]+)\.png"',r'src="diagramas/\1.svg"',cuerpo)
    html='''<!doctype html><html lang="es"><meta charset="utf-8"><title>Informe Primera Instancia AutoTaller Pro</title>
<style>@page{size:A4;margin:18mm 17mm}body{font:11pt/1.45 Arial,sans-serif;color:#272333}h1,h2,h3{color:#6d28d9;break-after:avoid}h1{font-size:28pt;margin-bottom:20mm}h2{font-size:19pt;margin-top:13mm}h3{font-size:14pt}p{orphans:3;widows:3}a{color:#5b21b6;overflow-wrap:anywhere}img{display:block;max-width:100%;max-height:235mm;margin:6mm auto;object-fit:contain}p:has(img){break-inside:avoid}table{width:100%;border-collapse:collapse;font-size:9pt;margin:5mm 0}th{background:#ede9fe}th,td{padding:6px;border:1px solid #d7d0e4;vertical-align:top}tr{break-inside:avoid}thead{display:table-header-group}code{font-size:9pt;background:#f5f2fa;overflow-wrap:anywhere}h2:first-of-type{break-before:page}</style>'''+cuerpo+'</html>'
    (CARPETA/'informe.html').write_text(html)
    print('Word editable y HTML generados con todas las figuras locales.')

if __name__=='__main__':main()
