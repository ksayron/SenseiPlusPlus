"""Sensei++ target-state use cases: editable mxGraph, previews and lab report.

Requires Pillow and python-docx. Rendered previews are derived from saved XML.
No changes to the application or existing coursework documents.
"""
from pathlib import Path
import math
import json
import re
import xml.etree.ElementTree as ET
from PIL import Image, ImageDraw, ImageFont
from docx import Document
from docx.shared import Mm, Pt, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.section import WD_SECTION_START, WD_ORIENT
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / 'docs/models/Sensei-UseCase.drawio'
PREVIEW = ROOT / 'docs/models/previews/use-case'
REPORT = ROOT / 'deliverables/Лабораторная работа 4 - Use Case Sensei++.docx'
MD = ROOT / 'docs/23-use-case-model.md'
FONT = 'C:/Windows/Fonts/times.ttf'
BOLD = 'C:/Windows/Fonts/timesbd.ttf'
UC = {
 1: ('Зарегистрироваться', 'Разработчик', 'Создать учётную запись для самостоятельного обучения.', 'FR18; ПТ-01'),
 2: ('Войти в систему', 'Разработчик', 'Получить доступ к функциям своей роли и собственным данным.', 'FR18; ПТ-01'),
 3: ('Управлять профилем\nи приватностью', 'Разработчик', 'Настроить язык и часовой пояс, разрешения на раскрытие; выгрузить или удалить собственные данные с просмотром зависимостей.', 'FR18–FR19; ПТ-01, ПТ-05'),
 4: ('Выбрать цели\nи маршрут обучения', 'Разработчик', 'Выбрать цель и маршрут по общим понятиям, увидеть объяснимые рекомендации тем без копирования личного прогресса.', 'FR04, FR09'),
 5: ('Изучить тему\nи материалы', 'Разработчик', 'Открыть опубликованный материал и справочное объяснение выбранного понятия.', 'FR05'),
 6: ('Пройти учебную\nсессию', 'Разработчик', 'Пройти сессию на 3, 5 или 10 заданий; приостановить её, пропустить задание или завершить. Выбрать обычную практику, интенсивный или экзаменационный режим.', 'FR06, FR08'),
 7: ('Выполнить\nупражнение', 'Разработчик', 'Предоставить ответ на закреплённую версию упражнения; получить детерминированную проверку объективного ответа либо явно обозначенную самооценку.', 'FR03, FR07'),
 8: ('Сохранить попытку,\nрезультат и помощь', 'Включаемый', 'Зафиксировать ответ, версию упражнения, вид результата и использованную помощь; не приравнивать самооценку к объективному доказательству знания.', 'FR07, FR13'),
 9: ('Получить подсказку', 'Разработчик', 'По запросу раскрыть авторскую подсказку или эталон и сохранить факт помощи, если режим допускает её.', 'FR07'),
 10: ('Запросить объяснение\nИИ по ответу', 'Разработчик', 'После результата по запросу получить отдельную модельную интерпретацию; отсутствие ИИ не блокирует упражнение.', 'FR24; ПТ-04'),
 11: ('Просмотреть историю,\nсвидетельства и профиль', 'Разработчик', 'Просмотреть личные попытки и наблюдения с источником, условиями, уровнем помощи и состоянием; различить модельную оценку и одобренный факт.', 'FR13; ПТ-03'),
 12: ('Повторить тему\nпо рекомендации', 'Разработчик', 'Выбрать рекомендованное повторение, перенести или отклонить его; выполнить практику по выбранной теме.', 'FR09'),
 13: ('Вести рабочие\nи учебные эпизоды', 'Разработчик', 'Создать, исправить или архивировать эпизод, указать контекст, личную роль, ограничения и вклад.', 'FR10'),
 14: ('Обсудить контекст\nи инженерные решения', 'Разработчик', 'Уточнить цель и ограничения, сохранить объяснения принятых решений, альтернативы и нерешённые вопросы.', 'FR11'),
 15: ('Подтвердить версию\nрассмотренного контекста', 'Разработчик', 'Явно подтвердить точный снимок контекста и рассмотренное обсуждение; подтверждение не доказывает безусловную правильность решений.', 'FR12'),
 16: ('Оспорить, исправить\nили отозвать наблюдение', 'Разработчик', 'При просмотре выбранного наблюдения подать возражение, исправить сведения или отозвать наблюдение, сохранив его происхождение и историю.', 'FR14'),
 17: ('Запросить интерпретацию\nконтекста у ИИ', 'Разработчик', 'По запросу получить отдельную интерпретацию разрешённого рабочего контекста и затем самостоятельно оценить её.', 'FR24; ПТ-04'),
 18: ('Создать и редактировать\nзапись опыта', 'Разработчик', 'Создать запись вручную либо из эпизода и свидетельств; вести редакции контекста, действий, личного вклада и результата.', 'FR15–FR16'),
 19: ('Запросить черновик\nопыта у ИИ', 'Разработчик', 'По запросу получить редактируемый черновик из выбранной активности. ИИ не подтверждает факты и не заменяет решение владельца.', 'FR15, FR24'),
 20: ('Подтвердить точную\nредакцию опыта', 'Разработчик', 'Рассмотреть факты, вклад и известный результат и одобрить текущую точную редакцию. Изменение фактов создаёт новый неподтверждённый черновик.', 'FR16'),
 21: ('Подготовить и\nрепетировать рассказ', 'Разработчик', 'Подготовить представление опыта для собеседования или ревью, отредактировать и отдельно просмотреть точную версию рассказа.', 'FR17'),
 22: ('Экспортировать\nпроверенный рассказ', 'Разработчик', 'Сохранить выбранную проверенную версию рассказа, основанную на одобренной редакции опыта; устаревшее одобрение не применяется к новым фактам.', 'FR17'),
 23: ('Вести каталог понятий\nи их связей', 'Автор', 'Создавать понятия, связи и предпосылки; каталог не ограничивается одним языком программирования.', 'FR01'),
 24: ('Подготовить версии\nматериалов и упражнений', 'Автор', 'Подготовить материалы, упражнения шести типов, ответы, правила проверки, подсказки, переводы и маршруты.', 'FR02–FR03'),
 25: ('Проверить и\nопубликовать контент', 'Автор', 'Опубликовать корректную проверенную версию; уже назначенные упражнения и прежние результаты продолжают ссылаться на старые версии.', 'FR02–FR03'),
 26: ('Вывести дефектный\nконтент из использования', 'Автор', 'Исключить версию из новых сессий и пакетов, сохранив старые попытки и историю.', 'FR02'),
 27: ('Управлять учётными\nзаписями и ролями', 'Администратор', 'Управлять учётными записями, доступом и назначением ролей; административные права не дают права подтверждать чужой опыт.', 'FR18'),
 28: ('Контролировать систему,\nкопировать и восстанавливать', 'Администратор', 'Контролировать приложение, БД и очереди; настраивать эксплуатационные параметры и ИИ-маршрут, вести безопасный аудит, создавать и проверять резервные копии и восстановление.', 'FR22'),
 29: ('Загрузить учебный\nпакет', 'Разработчик', 'Загрузить полный пакет закреплённых версий материалов; проверить целостность перед активацией.', 'FR20; СТ-ОФЛ-01'),
 30: ('Выполнить упражнение\nбез сети', 'Разработчик', 'Выполнить упражнение по ранее загруженному пакету и сохранить попытку локально. Авторские подсказки доступны; новая модельная оценка требует подключения и отдельного запроса.', 'FR20; СТ-ОФЛ-02, СТ-ОФЛ-08'),
 31: ('Синхронизировать\nличные данные', 'Разработчик', 'Передать локальные операции и получить изменения; повторная отправка не создаёт дубликаты, статусы принятия и конфликта видны пользователю.', 'FR20–FR21; ПТ-02'),
 32: ('Разрешить конфликт\nверсий', 'Разработчик', 'При конфликте выбрать либо объединить сохранённые черновики; подтверждение применяется только к явно выбранной версии.', 'FR21; СТ-ОФЛ-06'),
 33: ('Проверить ответы,\nверсии и связи контента', 'Включаемый', 'Обязательно проверить корректность опубликованных ответов, правила проверки и ссылки на понятия и версии.', 'FR02–FR03'),
 34: ('Просмотреть и разрешить\nпередачу контекста', 'Включаемый', 'Показать минимальные данные и ИИ-маршрут перед внешней передачей, исключить ненужное или отменить запрос. Предыдущее разрешение учитывается только для того же состава и назначения.', 'FR19, FR24; ПТ-04'),
 35: ('Проверить одобрение опыта\nи версии рассказа', 'Включаемый', 'Проверить точную одобренную редакцию опыта и отдельный просмотр экспортируемого материала. При отсутствии подходящего одобрения экспорт блокируется; система не одобряет факты автоматически.', 'FR16–FR17'),
 36: ('Импортировать выбранный\nконтекст из интеграции', 'Разработчик', 'По выбору владельца добавить разрешённый фрагмент контекста с источником и происхождением. Подключение интеграции не обязательно для ведения эпизода.', 'FR23'),
}
ACTORS = {
 'dev': 'Разработчик\n(пользователь)',
 'author': 'Автор учебных\nматериалов',
 'admin': 'Администратор\nсистемы',
}
# (extension, base, condition, extension point)
EXTENDS = [
 (9,7,'пользователь запросил помощь и режим разрешает подсказки','до отправки ответа'),
 (10,7,'пользователь запросил ИИ и доступна сеть','после получения результата'),
 (16,11,'пользователь выбрал действие над наблюдением','после выбора наблюдения'),
 (17,14,'пользователь запросил интерпретацию ИИ и доступна сеть','при уточнении контекста'),
 (19,18,'пользователь запросил черновик ИИ и доступна сеть','при подготовке черновика'),
 (32,31,'обнаружен конфликт изменяемых версий','при обработке конфликтующего чека'),
 (36,13,'пользователь выбрал разрешённый источник','при вводе контекста эпизода'),
]
INCLUDES = [(7,8),(30,8),(10,34),(17,34),(19,34),(22,35),(25,33)]

class Page:
    def __init__(self, file, slug, title, subtitle):
        self.slug, self.title = slug, title
        dia = ET.SubElement(file, 'diagram', id=slug, name=title)
        model = ET.SubElement(dia, 'mxGraphModel', dx='1400', dy='990', grid='1', gridSize='10',
           guides='1', tooltips='1', connect='1', arrows='1', fold='1', page='1',
           pageScale='1', pageWidth='1400', pageHeight='990', math='0', shadow='0')
        self.root = ET.SubElement(model,'root')
        ET.SubElement(self.root,'mxCell',id='0')
        ET.SubElement(self.root,'mxCell',id='1',parent='0')
        self.nodes, self.count = {}, 0
        self.box('title', title, 35,20,1330,35,'text',24,True)
        self.box('subtitle', subtitle,35,58,1330,30,'text',18)

    def box(self, ident, value, x,y,w,h, kind='uc', size=19, bold=False):
        styles = {'uc':'ellipse;whiteSpace=wrap;', 'actor':'shape=umlActor;verticalLabelPosition=bottom;verticalAlign=top;outlineConnect=0;',
          'boundary':'rounded=0;align=center;verticalAlign=top;spacingTop=12;',
          'text':'text;strokeColor=none;fillColor=none;align=center;whiteSpace=wrap;',
          'note':'shape=note;whiteSpace=wrap;align=left;spacing=12;'}
        style=styles[kind] + f'html=1;fontFamily=Times New Roman;fontSize={size};fontColor=#000000;strokeColor=#000000;fillColor=#ffffff;strokeWidth=1.4;'
        if bold: style+='fontStyle=1;'
        if kind=='text': style+='strokeColor=none;fillColor=none;'
        attrs=dict(id=ident,value=value.replace('\n','<br>'),style=style,vertex='1',parent='1',kind=kind)
        if ident.startswith('u'): attrs['useCase']=ident[1:]
        if kind=='actor': attrs['role']=ident
        cell=ET.SubElement(self.root,'mxCell',**attrs)
        ET.SubElement(cell,'mxGeometry',x=str(x),y=str(y),width=str(w),height=str(h),**{'as':'geometry'})
        self.nodes[ident]=(x,y,w,h,kind)
        return ident

    def uc(self,n,x,y,w=270,h=95):
        return self.box('u'+str(n),f'UC{n:02}\n'+UC[n][0],x,y,w,h)
    def actor(self,role,x,y): return self.box(role,ACTORS[role],x,y,60,85,'actor',17 if x>1250 else 19)
    def boundary(self,label='Информационная система Sensei++'):
        self.box('system',label,235,110,1030,755,'boundary',22,True)
    def note(self,text,x=245,y=885,w=1010,h=70): self.box('note'+str(self.count),text,x,y,w,h,'note',18)

    def edge(self,source,target,kind='assoc',points=None,sides=(1,.5,0,.5),label=None):
        self.count+=1
        arrow='none' if kind=='assoc' else ('block' if kind=='generalization' else 'open')
        label=label if label is not None else (f'«{kind}»' if kind in ('include','extend') else '')
        sx,sy,tx,ty=sides
        style=f'edgeStyle=none;rounded=0;html=1;fontFamily=Times New Roman;fontSize=18;labelBackgroundColor=#ffffff;strokeColor=#000000;strokeWidth=1.4;endArrow={arrow};endFill=0;startArrow=none;exitX={sx};exitY={sy};entryX={tx};entryY={ty};exitPerimeter=0;entryPerimeter=0;'
        if kind in ('include','extend'): style+='dashed=1;dashPattern=6 4;'
        c=ET.SubElement(self.root,'mxCell',id='e'+str(self.count),value=label,style=style,edge='1',parent='1',source=source,target=target,relation=kind)
        g=ET.SubElement(c,'mxGeometry',relative='1',**{'as':'geometry'})
        # Give short horizontal dependencies enough room for their stereotypes.
        # This label offset is persisted for diagrams.net and used by the preview.
        if label and not points and sy==ty==.5:
            a,b=self.nodes[source],self.nodes[target]
            mid_y=(a[1]+a[3]/2+b[1]+b[3]/2)/2
            offset=min(a[1],b[1])-18-mid_y
            ET.SubElement(g,'mxPoint',x='0',y=str(offset),**{'as':'offset'})
        if points:
            arr=ET.SubElement(g,'Array',**{'as':'points'})
            for x,y in points: ET.SubElement(arr,'mxPoint',x=str(x),y=str(y))
    def assoc(self,role,nums,channel=215,side='left'):
        for n in nums:
            ax,ay,aw,ah,_=self.nodes[role]; x,y,w,h,_=self.nodes['u'+str(n)]
            if side=='left': self.edge(role,'u'+str(n),points=[(channel,ay+ah*.5),(channel,y+h*.5)])
            else: self.edge(role,'u'+str(n),points=[(channel,ay+ah*.5),(channel,y+h*.5)],sides=(0,.5,1,.5))

def build_model():
    f=ET.Element('mxfile',host='app.diagrams.net',agent='Sensei++ coursework',version='26.0.0',compressed='false',type='device')
    p=Page(f,'overview','01 Общая диаграмма прецедентов','Целевая система • три роли • детализация связей на листах 03–06')
    p.boundary(); p.actor('dev',75,385); p.actor('author',1305,245); p.actor('admin',1305,655)
    p.box('learn','Обучение и развитие',280,155,380,30,'text',20,True)
    p.box('manage','Контент и эксплуатация',785,155,440,30,'text',20,True)
    for i,n in enumerate([4,6,11,13,18,22]): p.uc(n,290,205+i*102,335,86)
    for i,n in enumerate([23,24,25,26]): p.uc(n,865,205+i*102,335,86)
    p.uc(27,865,650,335,86); p.uc(28,865,752,335,86)
    p.assoc('dev',[4,6,11,13,18,22]); p.assoc('author',[23,24,25,26],1270,'right'); p.assoc('admin',[27,28],1270,'right')
    p.note('Автор и администратор наследуют функции разработчика для своих данных (лист 02).\nУчётная запись, автономная работа и синхронизация подробно показаны на листе 06.')

    p=Page(f,'actors','02 Иерархия актёров','Обобщение направлено от специализированной роли к общей роли')
    p.actor('dev',660,180); p.actor('author',360,445); p.actor('admin',950,445)
    p.edge('author','dev','generalization',[(390,350),(605,350),(605,222.5)],sides=(.5,0,0,.5))
    p.edge('admin','dev','generalization',[(980,350),(775,350),(775,222.5)],sides=(.5,0,1,.5))
    p.box('devdesc','Общие функции: вход, настройки, обучение, личные эпизоды,\nсвидетельства, опыт, экспорт, автономная работа и синхронизация.',305,115,790,50,'text',20)
    p.box('authordesc','Дополнительно: подготовка,\nпроверка и публикация контента.',230,575,340,80,'text',20)
    p.box('admindesc','Дополнительно: управление\nдоступом и эксплуатация системы.',815,575,390,80,'text',20)
    p.note('Обобщение описывает доступные функции, а не служебное подчинение.\nНаследование не открывает чужие личные данные и не разрешает подтверждать чужой опыт.',180,720,1040,115)

    p=Page(f,'learning','03 Обучение и свидетельства','Ассоциации — доступные пользователю цели; include — обязательный фрагмент; extend — условное дополнение')
    p.boundary(); p.actor('dev',75,410)
    for n,y in [(4,180),(5,325),(6,470),(12,615)]: p.uc(n,285,y,280,95)
    p.uc(7,685,310,270,105); p.uc(8,985,315,255,95)
    p.uc(9,690,170,270,90); p.uc(10,685,475,270,105); p.uc(34,985,480,255,105)
    p.uc(11,685,665,270,105); p.uc(16,985,670,255,95)
    p.assoc('dev',[4,5,6,12],215)
    # Public detailed actions connect through a separate clear lane.
    p.edge('dev','u7',points=[(195,452.5),(195,290),(650,290),(650,362.5)])
    p.edge('dev','u11',points=[(185,452.5),(185,810),(650,810),(650,717.5)])
    p.edge('u7','u8','include')
    p.edge('u9','u7','extend',sides=(.5,1,.5,0))
    p.edge('u10','u7','extend',sides=(.5,0,.5,1))
    p.edge('u10','u34','include')
    p.edge('u16','u11','extend',sides=(0,.5,1,.5))
    p.note('Точки расширения: UC07 — до ответа и после результата; UC11 — после выбора наблюдения.\nПодсказка и ИИ выполняются по запросу. Тип проверки и использованная помощь сохраняются отдельно.')

    p=Page(f,'work-experience','04 Осмысление работы и профессиональный опыт','Подтверждение контекста и подтверждение опыта — самостоятельные решения владельца точной версии')
    p.boundary(); p.actor('dev',75,405)
    for n,y in [(13,180),(14,370),(15,600)]: p.uc(n,285,y,270,100)
    p.uc(36,610,180,270,100); p.uc(17,610,370,270,100)
    for n,y in [(18,180),(20,370),(21,565),(22,725)]: p.uc(n,925,y,285,100)
    p.uc(19,610,525,270,100); p.uc(34,610,690,270,110)
    p.uc(35,285,740,270,95)
    p.assoc('dev',[13,14,15],215)
    # Association lane between columns, routed above/below other nodes.
    p.edge('dev','u18',points=[(180,447.5),(180,175),(900,175),(900,230)])
    for n in [20,21,22]:
        _,y,_,h,_=p.nodes['u'+str(n)]
        p.edge('dev','u'+str(n),points=[(185,447.5),(185,850),(900,850),(900,y+h*.5)])
    p.edge('u36','u13','extend',sides=(0,.5,1,.5))
    p.edge('u17','u14','extend',sides=(0,.5,1,.5))
    p.edge('u19','u18','extend',points=[(895,575),(895,295),(1067.5,295)],sides=(1,.5,.5,1))
    p.edge('u17','u34','include',points=[(590,420),(590,745)],sides=(0,.5,0,.5))
    p.edge('u19','u34','include',sides=(.5,1,.5,0))
    p.edge('u22','u35','include',points=[(1067.5,840),(575,840),(575,787.5)],sides=(.5,1,1,.5))
    p.note('Точки расширения: UC13 — ввод контекста; UC14 — уточнение контекста; UC18 — подготовка черновика.\nИИ не подтверждает факты. Для экспорта проверяется и редакция опыта, и просмотренная версия рассказа.')

    p=Page(f,'content-operations','05 Учебный контент и администрирование','Автор управляет общим контентом; администратор управляет доступом и эксплуатацией')
    p.boundary(); p.actor('author',75,345); p.actor('admin',1305,535)
    for n,y in [(23,195),(24,340),(25,485),(26,675)]: p.uc(n,285,y,300,105)
    p.uc(33,655,485,290,105)
    p.uc(27,930,220,290,110); p.uc(28,930,665,290,115)
    p.assoc('author',[23,24,25,26],215); p.assoc('admin',[27,28],1270,'right')
    p.edge('u25','u33','include')
    p.note('Публикация включает обязательную проверку контента. Вывод версии из использования сохраняет историю.\nАдминистратор не подтверждает чужой опыт; автор не получает доступ к чужим частным попыткам.')

    p=Page(f,'access-offline','06 Доступ и автономная работа','Регистрация и вход показаны для роли пользователя до и после создания учётной записи')
    p.boundary(); p.actor('dev',75,410)
    for n,y in [(1,180),(2,350),(3,565)]: p.uc(n,285,y,290,110)
    for n,y in [(29,180),(30,350),(31,565)]: p.uc(n,685,y,290,110)
    p.uc(8,1010,350,235,110); p.uc(32,1010,565,235,110)
    p.assoc('dev',[1,2,3],215)
    for n in [29,30,31]:
        _,y,_,h,_=p.nodes['u'+str(n)]
        p.edge('dev','u'+str(n),points=[(185,452.5),(185,785),(650,785),(650,y+h*.5)])
    p.edge('u30','u8','include'); p.edge('u32','u31','extend',sides=(0,.5,1,.5))
    p.note('Точка расширения UC31 — обработка конфликтующего чека. Данные сохраняются до решения пользователя.\nВход — предусловие защищённых операций, а не include каждой функции. Синхронизация не запускает ИИ автоматически.')

    ET.indent(f,space='  ')
    MODEL.write_bytes(ET.tostring(f,encoding='utf-8',xml_declaration=True))

def style_dict(s): return dict(x.split('=',1) for x in s.split(';') if '=' in x)
def clean(s): return re.sub('<[^>]+>','',s.replace('<br>','\n'))

def render_model():
    """Render actual persisted mxGraph geometry and explicit edge routes."""
    PREVIEW.mkdir(parents=True,exist_ok=True)
    f=ET.parse(MODEL).getroot()
    outputs=[]
    for dia in f.findall('diagram'):
        scale=2
        im=Image.new('RGB',(1400*scale,990*scale),'white'); d=ImageDraw.Draw(im)
        nodes={}
        def pt(p): return tuple(round(v*scale) for v in p)
        for c in dia.findall('.//mxCell[@vertex="1"]'):
            g=c.find('mxGeometry'); nodes[c.get('id')]=(float(g.get('x')),float(g.get('y')),float(g.get('width')),float(g.get('height')),c)
        # Edges are rendered first; symbols and labels cover endpoints naturally.
        labels=[]
        for c in dia.findall('.//mxCell[@edge="1"]'):
            st=style_dict(c.get('style')); a=nodes[c.get('source')]; b=nodes[c.get('target')]
            start=(a[0]+a[2]*float(st['exitX']),a[1]+a[3]*float(st['exitY']))
            end=(b[0]+b[2]*float(st['entryX']),b[1]+b[3]*float(st['entryY']))
            points=[start]+[(float(p.get('x')),float(p.get('y'))) for p in c.findall('.//Array/mxPoint')]+[end]
            for pa,pb in zip(points,points[1:]):
                if st.get('dashed')=='1':
                    dist=math.dist(pa,pb)
                    for k in range(0,int(dist),12):
                        q=min(k+7,dist)
                        d.line([pt((pa[0]+(pb[0]-pa[0])*k/dist,pa[1]+(pb[1]-pa[1])*k/dist)),pt((pa[0]+(pb[0]-pa[0])*q/dist,pa[1]+(pb[1]-pa[1])*q/dist))],fill='black',width=3)
                else: d.line([pt(pa),pt(pb)],fill='black',width=3)
            if st['endArrow']!='none':
                prev=next(p for p in reversed(points[:-1]) if p!=end)
                dx,dy=end[0]-prev[0],end[1]-prev[1]; norm=math.hypot(dx,dy); dx/=norm; dy/=norm
                length=18 if st['endArrow']=='block' else 13
                left=(end[0]-length*dx-7*dy,end[1]-length*dy+7*dx)
                right=(end[0]-length*dx+7*dy,end[1]-length*dy-7*dx)
                if st['endArrow']=='block': d.polygon([pt(end),pt(left),pt(right)],fill='white',outline='black',width=3)
                else: d.line([pt(left),pt(end),pt(right)],fill='black',width=3)
            if c.get('value'):
                lengths=[math.dist(a,b) for a,b in zip(points,points[1:])]; target=sum(lengths)/2
                for i,length in enumerate(lengths):
                    if target<=length:
                        a,b=points[i],points[i+1]; t=target/length if length else 0
                        off=c.find('mxGeometry/mxPoint[@as="offset"]')
                        ox=float(off.get('x')) if off is not None else 0
                        oy=float(off.get('y')) if off is not None else 0
                        labels.append(((a[0]+(b[0]-a[0])*t+ox,a[1]+(b[1]-a[1])*t+oy-12),c.get('value'))); break
                    target-=length
        # Boundary first, with no fill, to avoid hiding its use cases and edges.
        ordered=sorted(nodes.values(),key=lambda n:0 if n[4].get('kind')=='boundary' else 1)
        for x,y,w,h,c in ordered:
            kind=c.get('kind'); st=style_dict(c.get('style')); rect=[pt((x,y)),pt((x+w,y+h))]
            if kind=='uc': d.ellipse(rect,fill='white',outline='black',width=3)
            elif kind=='boundary': d.rectangle(rect,outline='black',width=3)
            elif kind=='note':
                poly=[(x,y),(x+w-18,y),(x+w,y+18),(x+w,y+h),(x,y+h)]
                d.polygon([pt(p) for p in poly],fill='white',outline='black',width=2)
                d.line([pt((x+w-18,y)),pt((x+w-18,y+18)),pt((x+w,y+18))],fill='black',width=2)
            elif kind=='actor':
                cx=x+w/2
                d.ellipse([pt((cx-12,y)),pt((cx+12,y+24))],fill='white',outline='black',width=3)
                for a,b in [((cx,y+24),(cx,y+58)),((cx-25,y+36),(cx+25,y+36)),((cx,y+58),(cx-22,y+83)),((cx,y+58),(cx+22,y+83))]: d.line([pt(a),pt(b)],fill='black',width=3)
            text=clean(c.get('value','')); size=int(st.get('fontSize',19)); font=ImageFont.truetype(BOLD if st.get('fontStyle')=='1' else FONT,size*scale)
            lineh=size*1.16
            lines=text.split('\n')
            if kind=='actor': top=y+h+7
            elif kind=='boundary': top=y+12
            elif kind=='note': top=y+13
            else: top=y+(h-lenh*len(lines))/2 if (lenh:=lineh) else y
            for i,line in enumerate(lines):
                tw=d.textlength(line,font=font)
                if kind not in ('text','actor','boundary') and tw>(w-16)*scale:
                    raise ValueError(f'Text exceeds node {dia.get("id")}/{c.get("id")}: {line}')
                lx=x+13 if kind=='note' else x+w/2-tw/(2*scale)
                d.text(pt((lx,top+i*lineh)),line,font=font,fill='black')
        for (x,y),label in labels:
            font=ImageFont.truetype(FONT,18*scale); tw=d.textlength(label,font=font)
            d.rectangle([pt((x-tw/(2*scale)-3,y-2)),pt((x+tw/(2*scale)+3,y+21))],fill='white')
            d.text(pt((x-tw/(2*scale),y)),label,font=font,fill='black')
        path=PREVIEW/(dia.get('id')+'.png'); im.save(path); outputs.append((dia.get('name'),path))
    return outputs

INTRO = 'Разработана модель вариантов использования планируемой информационной системы Sensei++. Она показывает цели трёх ролей, их иерархию, взаимодействие с публичными прецедентами и обязательные либо условные связи между прецедентами. Модель описывает целевое поведение системы и не оценивает готовность программного кода.'
SCOPE = 'Основа модели — анализ предметной области и требования в docs/12-domain-analysis-and-requirements.md, функциональная модель FR01–FR24 в docs/14-functional-model-idef0.md и отчёт лабораторной работы 1. По принятому ограничению рассматриваются только разработчик, автор учебных материалов и администратор системы. Организационные роли и командные функции из расширенного видения лабораторной работы 1 отложены. Гость, абстрактный пользователь и внешний ИИ-провайдер не вводятся как дополнительные актёры.'
HIERARCHY = 'Разработчик представляет общую роль пользователя: учится и распоряжается собственными данными. Автор учебных материалов и администратор специализируют эту роль, сохраняя возможность личного обучения и ведения своего опыта. Автор дополнительно управляет каталогом, администратор — учётными записями и эксплуатацией. Автор и администратор не наследуются друг от друга. Обобщение не означает доступ к чужим ответам, наблюдениям или право подтверждать чужой опыт.'
SOURCES = [
 ('OMG UML 2.5.1, раздел 18 Use Cases','https://www.omg.org/spec/UML/2.5.1'),
 ('Sparx Systems UML Tutorial, классификация диаграмм','https://sparxsystems.com/downloads/whitepapers/UML_Tutorial_Part_1_Introduction.pdf'),
 ('IBM Rational Unified Process, фазы проекта','https://www.ibm.com/docs/en/rational-clearquest/10.0.8?topic=settings-project-planning'),
 ('Visual Paradigm, создание диаграмм прецедентов','https://www.visual-paradigm.com/support/documents/vpuserguide/94/2575/6362_drawinguseca.html'),
 ('IBM, отношения extend','https://www.ibm.com/docs/en/dma?topic=diagrams-extend-relationships'),
]
THEORY = [
 ('Unified Process и UML', 'Unified Process (UP) — итерационный и инкрементальный процесс разработки, ориентированный на варианты использования, архитектуру и раннее снижение рисков. Разработка проходит фазы начала, уточнения, конструирования и перехода; каждая фаза может включать несколько итераций. Rational Unified Process (RUP) — конкретизация UP. UML — унифицированный язык моделирования для описания структуры и поведения системы. UP задаёт организацию разработки, а UML предоставляет средства представления моделей. [1–3]'),
 ('Основные диаграммы UML 2 0', 'В UML 2.0 выделяют 13 основных видов. Структурные: классов, объектов, пакетов, компонентов, составной структуры и развёртывания. Поведенческие: вариантов использования, деятельности и состояний. Диаграммы взаимодействия как часть поведенческих: последовательности, коммуникации, обзора взаимодействия и временная диаграмма. В более поздних версиях UML отдельно выделена диаграмма профилей; поэтому современный список часто содержит 14 видов. [2]'),
 ('CASE средства', 'Для UML-моделирования подходят Enterprise Architect, Visual Paradigm и IBM Rational Software Architect. В работе используется diagrams.net (draw.io): фигуры, подписи и связи сохраняются как редактируемые объекты. Специализированные CASE-средства также поддерживают семантические модели и связи между их элементами. [2, 4, 5]'),
 ('Назначение диаграммы прецедентов', 'Диаграмма показывает функциональное назначение системы с точки зрения внешних ролей: какие цели они достигают и какие прецеденты участвуют в этом поведении. Она помогает согласовать границы системы и функциональные требования. Порядок действий и переходы состояний раскрываются другими UML-диаграммами. [1, 4]'),
 ('Нотация', 'Актёр обозначается фигурой человека, прецедент — овалом, граница системы — прямоугольником с названием. Ассоциация актёра с прецедентом — сплошная линия. Include — пунктирная стрелка от базового прецедента к обязательному включаемому поведению. Extend — пунктирная стрелка от условного расширения к базовому прецеденту. Обобщение — сплошная линия с незакрашенным треугольником в сторону общей роли. Комментарий — лист с загнутым углом. У расширения задаются условие и точка расширения. Название Uses из методических указаний здесь соответствует обычной ассоциации актёра и прецедента; отдельный стереотип «uses» не применяется. [1, 5]'),
]

def build_markdown(outputs):
    lines=['# Лабораторная работа 4 — UML диаграмма прецедентов Sensei++','',INTRO,'',
      '**Тема:** Объектно-ориентированное моделирование. UML — диаграммы поведения.',
      '**Цель:** Изучить UML и спроектировать функциональность информационной системы с помощью диаграмм вариантов использования.','',
      '[Редактируемая диаграмма](models/Sensei-UseCase.drawio) · [Отчёт Word](../deliverables/Лабораторная%20работа%204%20-%20Use%20Case%20Sensei++.docx)','',
      '## 1 Теоретические вопросы','']
    for title,text in THEORY: lines += ['### '+title,'',text,'']
    lines+=['## 2 Постановка задачи','',SCOPE,'','Приложения, сервер, автономное хранилище и средства проверки входят в границу Sensei++. Подключение репозитория и ИИ не обязательно. Интерпретация ИИ, самооценка и подтверждение владельцем сохраняются раздельно.','',
      '## 3 Актёры и их иерархия','',HIERARCHY,'',
      '| Роль | Ответственность |','| --- | --- |',
      '| Разработчик | Учебная практика, личные эпизоды, свидетельства, подтверждение опыта, приватность и синхронизация. |',
      '| Автор учебных материалов | Общие функции для своих данных и ведение понятий, версий материалов, упражнений и маршрутов. |',
      '| Администратор системы | Общие функции для своих данных и управление доступом, мониторинг, резервное копирование и восстановление. |','',
      '## 4 Каталог прецедентов и публичные взаимодействия','',
      'Публичные прецеденты доступны через взаимодействие актёра с системой. UC08, UC33, UC34 и UC35 представлены как включаемые фрагменты. Остальные прецеденты имеют пользовательскую цель; прямые линии к расширениям не повторяются, если участие того же актёра уже показано у базового прецедента. Автор и администратор наследуют все личные функции разработчика. Регистрация и вход показаны через одну роль в разные моменты работы с системой.','',
      '| Код | Прецедент | Прямая роль | Требования |','| --- | --- | --- | --- |']
    for n,(name,role,desc,refs) in UC.items(): lines.append(f'| UC{n:02} | {name.replace(chr(10)," ")} | {role} | {refs} |')
    lines+=['','## 5 Отношения между прецедентами','',
      '### Обязательное включение','',
      '| Базовый прецедент | Включаемый фрагмент |','| --- | --- |']
    for a,b in INCLUDES: lines.append(f'| UC{a:02} | UC{b:02} — {UC[b][0].replace(chr(10)," ")} |')
    lines+=['','### Условное расширение','',
      '| Расширение → база | Условие | Точка расширения базы |','| --- | --- | --- |']
    for a,b,cond,ep in EXTENDS: lines.append(f'| UC{a:02} → UC{b:02} | {cond} | {ep} |')
    lines+=['','Связи не задают порядок выполнения. Вход, наличие загруженного пакета и существование рассматриваемой редакции задаются предусловиями. Подтверждение контекста (UC15) и опыта (UC20) не включается автоматически в обсуждение или редактирование: пользователь вправе завершить их без подтверждения. UC22 проверяет уже существующее одобрение, а не одобряет данные за владельца.','',
      '## 6 Диаграммы','']
    for title,path in outputs: lines+=['### '+title,'',f'![{title}]({path.relative_to(ROOT / "docs").as_posix()})','']
    lines+=['## 7 Описания прецедентов','']
    for n,(name,role,desc,refs) in UC.items(): lines+=[f'**UC{n:02} — {name.replace(chr(10)," ")}.** {desc}','']
    lines+=['## 8 Вывод','',
      'Модель связывает три роли с обучением, осмыслением инженерной работы, накоплением свидетельств, ведением опыта и эксплуатацией. Обязательные проверки отделены от необязательной помощи. Право подтвердить точные личные сведения остаётся у их владельца. Все 24 функциональных требования существующей модели FR01–FR24 отражены в каталоге прецедентов.','',
      '## Источники','',
      'Локальные источники: [требования к целевой системе](12-domain-analysis-and-requirements.md), [FR01–FR24 и IDEF0](14-functional-model-idef0.md), отчёт лабораторной работы 1 в `deliverables`. Оформление: `NODEJS_6SEM/lab1-UseCase-ReloPlanner.drawio` и `DB_5SEM/Docs/Diagrams/StockLab-UseCase.drawio`.','']
    for i,(name,url) in enumerate(SOURCES,1): lines.append(f'{i}. [{name}]({url}).')
    MD.write_text('\n'.join(lines)+'\n',encoding='utf-8')

def xmlflag(el,name,val=None):
    x=OxmlElement('w:'+name)
    if val is not None: x.set(qn('w:val'),val)
    el.append(x); return x

def build_docx(outputs):
    doc=Document(); sec=doc.sections[0]
    # Same academic baseline as the existing Lab 1 deliverable.
    sec.page_width=Mm(210); sec.page_height=Mm(297)
    sec.top_margin=Mm(20); sec.bottom_margin=Mm(20); sec.left_margin=Mm(25); sec.right_margin=Mm(15)
    for name in ['Normal','Title','Heading 1','Heading 2','Caption']:
        s=doc.styles[name]; s.font.name='Times New Roman'; s.font.color.rgb=RGBColor(0,0,0)
        s.font.size=Pt(12 if name=='Normal' else (18 if name=='Title' else 14 if name.startswith('Heading') else 11))
    normal=doc.styles['Normal']; normal.paragraph_format.line_spacing=1.15; normal.paragraph_format.space_after=Pt(6)
    for name in ['Heading 1','Heading 2']:
        doc.styles[name].paragraph_format.keep_with_next=True
        doc.styles[name].paragraph_format.space_before=Pt(8)
        doc.styles[name].paragraph_format.space_after=Pt(4)
    for style in doc.styles:
        for border in list(style.element.findall('.//'+qn('w:pBdr'))): border.getparent().remove(border)
    footer=sec.footer.paragraphs[0]; footer.alignment=WD_ALIGN_PARAGRAPH.CENTER
    field=xmlflag(footer._p,'fldSimple'); field.set(qn('w:instr'),'PAGE')
    fr=OxmlElement('w:r'); ft=OxmlElement('w:t'); ft.text='1'; fr.append(ft); field.append(fr)
    doc.core_properties.title='Лабораторная работа 4 UML диаграммы прецедентов Sensei++'
    doc.core_properties.subject='Целевая модель с тремя ролями'
    doc.core_properties.author=''
    doc.add_paragraph('Лабораторная работа 4',style='Title')
    doc.add_paragraph('UML диаграммы прецедентов Sensei++',style='Title')
    doc.add_paragraph('Объектно-ориентированное моделирование  UML диаграммы поведения')
    doc.add_paragraph('Цель работы — изучить методологию UML и спроектировать функциональность информационной системы средствами диаграмм вариантов использования.')
    doc.add_paragraph(INTRO)
    doc.add_heading('1 Теоретические вопросы',level=1)
    for title,text in THEORY:
        doc.add_heading(title,level=2); doc.add_paragraph(text)
    doc.add_heading('2 Практическое задание и границы системы',level=1)
    doc.add_paragraph(SCOPE)
    doc.add_paragraph('В границу Sensei++ входят клиент, сервер, автономное хранилище и средства проверки. Подключение репозитория и ИИ не является условием начала работы. Вход и существование выбранной версии задаются предусловиями защищённых прецедентов.')
    doc.add_heading('3 Актёры и иерархия',level=1); doc.add_paragraph(HIERARCHY)
    doc.add_heading('4 Публичные прецеденты',level=1)
    doc.add_paragraph('Разработчик взаимодействует с личными прецедентами UC01–UC07, UC09–UC22, UC29–UC32 и UC36. Автор дополнительно взаимодействует с UC23–UC26; администратор — с UC27–UC28. UC08, UC33, UC34 и UC35 используются как обязательные включаемые фрагменты. Расширения доступны через базовый сценарий того же актёра. Полный состав и связи показаны на шести диаграммах.')
    doc.add_heading('5 Связи прецедентов',level=1)
    for a,b in INCLUDES: doc.add_paragraph(f'UC{a:02} → UC{b:02} «include»: {UC[b][0].replace(chr(10)," ").lower()}.')
    for a,b,cond,ep in EXTENDS: doc.add_paragraph(f'UC{a:02} → UC{b:02} «extend»: {cond}. Точка расширения UC{b:02}: {ep}.')
    doc.add_paragraph('Эти связи не задают последовательность действий. Подтверждения UC15 и UC20 выполняются отдельно по решению владельца. Экспорт UC22 проверяет существующее одобрение точной версии и просмотр рассказа; он не подтверждает факты автоматически. Синхронизация не запускает ИИ без отдельного запроса.')
    # Each readable, landscape diagram gets its own page.
    for title,path in outputs:
        s=doc.add_section(WD_SECTION_START.NEW_PAGE); s.orientation=WD_ORIENT.LANDSCAPE
        s.page_width=Mm(297); s.page_height=Mm(210); s.left_margin=s.right_margin=Mm(15); s.top_margin=s.bottom_margin=Mm(12)
        p=doc.add_paragraph(); p.alignment=WD_ALIGN_PARAGRAPH.CENTER
        p.paragraph_format.space_after=Pt(0)
        p.add_run().add_picture(str(path),width=Mm(258))
        drawing=p._p.find('.//'+qn('wp:docPr'))
        if drawing is not None: drawing.set('descr',title+' — три роли и связанные варианты использования')
    s=doc.add_section(WD_SECTION_START.NEW_PAGE); s.orientation=WD_ORIENT.PORTRAIT
    s.page_width=Mm(210); s.page_height=Mm(297); s.left_margin=Mm(25); s.right_margin=Mm(15); s.top_margin=s.bottom_margin=Mm(20)
    doc.add_heading('6 Каталог прецедентов',level=1)
    doc.add_paragraph('Названия и коды едины для всех листов. FR01–FR24 — требования существующей функциональной модели; ПТ и СТ-ОФЛ — требования отчёта лабораторной работы 1. Организационные роли исключены из рассматриваемого объёма по принятому ограничению.')
    for n,(name,role,desc,refs) in UC.items():
        doc.add_heading(f'UC{n:02} {name.replace(chr(10)," ")}',level=2)
        doc.add_paragraph(f'{desc} Участие: {role.lower()}. Требования: {refs}.')
    doc.add_heading('7 Вывод',level=1)
    doc.add_paragraph('Разработана целевая модель Sensei++ с тремя ролями и 36 прецедентами. Показаны иерархия актёров, публичные взаимодействия, обязательные включения и условные расширения. Модель охватывает FR01–FR24 и сохраняет явное подтверждение личных сведений владельцем.')
    doc.add_heading('Источники',level=1)
    source_intro=doc.add_paragraph('Локальные основания: отчёт лабораторной работы 1; docs/12-domain-analysis-and-requirements.md; docs/14-functional-model-idef0.md. Образцы оформления: lab1-UseCase-ReloPlanner.drawio и StockLab-UseCase.drawio в проектах NODEJS_6SEM и DB_5SEM.')
    source_intro.paragraph_format.keep_with_next=True
    for i,(title,url) in enumerate(SOURCES,1):
        p=doc.add_paragraph(f'[{i}] {title}. {url}')
        p.paragraph_format.space_after=Pt(3)
        p.paragraph_format.keep_with_next=i<len(SOURCES)
    REPORT.parent.mkdir(exist_ok=True); doc.save(REPORT)

def verify():
    f=ET.parse(MODEL).getroot(); seen=set(); occurrences=0
    for dia in f.findall('diagram'):
        cells=dia.findall('.//mxCell'); ids=[c.get('id') for c in cells]
        assert len(ids)==len(set(ids)),dia.get('name')
        byid={c.get('id'):c for c in cells}
        for c in cells:
            if c.get('kind')=='actor':
                assert c.get('role') in ACTORS; seen.add(c.get('role'))
            if c.get('useCase'): assert int(c.get('useCase')) in UC; occurrences+=1
            if c.get('edge')=='1':
                a,b=byid[c.get('source')],byid[c.get('target')]
                rel=c.get('relation'); st=style_dict(c.get('style'))
                if rel=='assoc': assert {a.get('kind'),b.get('kind')}=={'actor','uc'} and st['endArrow']=='none'
                elif rel=='generalization': assert a.get('kind')==b.get('kind')=='actor' and st['endArrow']=='block' and st['endFill']=='0'
                else:
                    assert a.get('kind')==b.get('kind')=='uc' and st['dashed']=='1' and st['endArrow']=='open'
                    pair=(int(a.get('useCase')),int(b.get('useCase')))
                    assert pair in (INCLUDES if rel=='include' else [(a,b) for a,b,_,_ in EXTENDS])
        # Geometric invariants for readable system boundaries.
        boundary=byid.get('system')
        if boundary is not None:
            for c in cells:
                if c.get('kind')=='uc':
                    g=c.find('mxGeometry'); x,y,w,h=[float(g.get(k)) for k in ('x','y','width','height')]
                    assert 235<=x and x+w<=1265 and 145<=y and y+h<=865,(dia.get('name'),c.get('id'))
    shown={int(c.get('useCase')) for c in f.findall('.//mxCell') if c.get('useCase')}
    assert shown==set(UC) and seen==set(ACTORS)
    refs=' '.join(v[3] for v in UC.values())
    missing=[]
    for n in range(1,25):
        if f'FR{n:02}' in refs: continue
        if not any(int(a)<=n<=int(b) for a,b in re.findall(r'FR(\d+)–FR(\d+)',refs)): missing.append(n)
    assert not missing,missing
    summary={'pages':len(f.findall('diagram')),'actor_roles':list(ACTORS.values()),'unique_use_cases':len(UC),
       'includes':len(INCLUDES),'extends':len(EXTENDS),'requirements_covered':'FR01–FR24','xml_references':'valid'}
    (PREVIEW/'verification.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2),encoding='utf-8')
    print(json.dumps(summary,ensure_ascii=False))

if __name__=='__main__':
    build_model(); outputs=render_model(); build_markdown(outputs); build_docx(outputs); verify()
