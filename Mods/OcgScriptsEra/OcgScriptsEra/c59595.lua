--ARG☆S-ヴィクトリーアスリーテス / ARG☆S-Victory Athlethes
local s,id=c59595,59595
function s.initial_effect(c)
	c:SetUniqueOnField(1,0,id)
	c:EnableReviveLimit()
	--Xyz Summon: 2+ Level 4 monsters; 1st selected Xyz Material determines Awakening & Bond Level
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(1165)
	e0:SetType(EFFECT_TYPE_FIELD)
	e0:SetCode(EFFECT_SPSUMMON_PROC)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCondition(s.xyzcon)
	e0:SetTarget(s.xyztg)
	e0:SetOperation(s.xyzop)
	e0:SetValue(SUMMON_TYPE_XYZ)
	c:RegisterEffect(e0)
	--①a Awakened: cannot be targeted by opponent's card effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e1:SetCondition(s.awakencon)
	e1:SetValue(aux.tgoval)
	c:RegisterEffect(e1)
	--①b Awakened: gain Bond Level (0-20) * 100 ATK/DEF
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_SINGLE)
	e1b:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetCode(EFFECT_UPDATE_ATTACK)
	e1b:SetCondition(s.awakencon)
	e1b:SetValue(s.bondval)
	c:RegisterEffect(e1b)
	local e1c=e1b:Clone()
	e1c:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(e1c)
	--①c Awakened + Bond >= 20: opponent cannot activate cards or effects during the Battle Phase
	local e1d=Effect.CreateEffect(c)
	e1d:SetType(EFFECT_TYPE_FIELD)
	e1d:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1d:SetCode(EFFECT_CANNOT_ACTIVATE)
	e1d:SetRange(LOCATION_MZONE)
	e1d:SetTargetRange(0,1)
	e1d:SetCondition(s.bpcon)
	e1d:SetValue(1)
	c:RegisterEffect(e1d)
	--② Mandatory on Xyz Summon: can attack up to the number of distinct Argostars Continuous Traps in field/GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetCondition(s.atkcon)
	e2:SetOperation(s.atkop)
	c:RegisterEffect(e2)
	--③ Start of Battle Phase: detach all materials; place up to that many Argostars Continuous Traps face-up in S/T Zone
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetCost(s.plcost)
	e3:SetTarget(s.pltg)
	e3:SetOperation(s.plop)
	c:RegisterEffect(e3)
end

function s.mfilter(c,xyzc)
	return c:IsFaceup() and c:IsCanBeXyzMaterial(xyzc) and c:IsXyzLevel(xyzc,4)
end
function s.gcheck(g,tp,xyzc)
	return Duel.GetLocationCountFromEx(tp,tp,g,xyzc)>0
end
function s.m1ok(c,mg,tp,xyzc,minc)
	local rest=mg:Clone()
	rest:RemoveCard(c)
	return rest:CheckSubGroup(s.restcheck,minc-1,math.min(4,#rest),c,tp,xyzc)
end
function s.restcheck(g,m1,tp,xyzc)
	local all=g:Clone()
	all:AddCard(m1)
	return Duel.GetLocationCountFromEx(tp,tp,all,xyzc)>0
end
function s.xyzcon(e,c,og,min,max)
	if c==nil then return true end
	local tp=c:GetControler()
	local mg=og and og:Filter(s.mfilter,nil,c) or Duel.GetMatchingGroup(s.mfilter,tp,LOCATION_MZONE,0,nil,c)
	local minc=math.max(2,min or 2)
	local maxc=math.min(5,max or 5)
	if #mg<minc then return false end
	return mg:CheckSubGroup(s.gcheck,minc,maxc,tp,c)
end
function s.xyztg(e,tp,eg,ep,ev,re,r,rp,chk,c,og,min,max)
	local mg=og and og:Filter(s.mfilter,nil,c) or Duel.GetMatchingGroup(s.mfilter,tp,LOCATION_MZONE,0,nil,c)
	local minc=math.max(2,min or 2)
	local maxc=math.min(5,max or 5)
	--Step 1: Select 1st Xyz Material (determines Awakening & Bond character)
	local firstPool=mg:Filter(s.m1ok,nil,mg,tp,c,minc)
	if #firstPool==0 then return false end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local g1=firstPool:Select(tp,1,1,nil)
	local m1=g1:GetFirst()
	if not m1 then return false end
	--Step 2: Select remaining Xyz Materials
	local rest=mg:Clone()
	rest:RemoveCard(m1)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local g2=rest:SelectSubGroup(tp,s.restcheck,true,minc-1,math.min(maxc-1,#rest),m1,tp,c)
	if not g2 then return false end
	g2:AddCard(m1)
	g2:KeepAlive()
	e:SetLabelObject(g2)
	e:SetLabel(m1:IsSetCard(SET_ARGOSTARS) and Era.OriginCode(m1) or 0)
	return true
end
function s.xyzop(e,tp,eg,ep,ev,re,r,rp,c,og,min,max)
	local g=e:GetLabelObject()
	local firstCode=e:GetLabel()
	if not g then return end
	c:SetMaterial(g)
	Duel.Overlay(c,g)
	g:DeleteGroup()
	if firstCode>0 then
		c:RegisterFlagEffect(ERA_FLAG_ARGOSTARS_AWAKENED,RESET_EVENT+RESETS_STANDARD-RESET_TOFIELD,EFFECT_FLAG_CLIENT_HINT,1,firstCode,0)
	end
end

function s.awakencon(e)
	return e:GetHandler():GetFlagEffect(ERA_FLAG_ARGOSTARS_AWAKENED)>0
end
function s.getbond(c,tp)
	if c:GetFlagEffect(ERA_FLAG_ARGOSTARS_AWAKENED)==0 then return 0 end
	local code=c:GetFlagEffectLabel(ERA_FLAG_ARGOSTARS_AWAKENED)
	if not code or code<=0 then return 0 end
	local b=Era.Get("argostars_bond",tp,code)
	if b<0 then b=0 elseif b>20 then b=20 end
	return b
end
function s.bondval(e,c)
	return s.getbond(c,e:GetHandlerPlayer())*100
end
function s.bpcon(e)
	local c=e:GetHandler()
	local ph=Duel.GetCurrentPhase()
	return s.awakencon(e) and ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
		and s.getbond(c,e:GetHandlerPlayer())>=20
end

function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ)
end
function s.trapfilter(c)
	return c:IsFaceupEx() and c:IsSetCard(SET_ARGOSTARS) and c:IsType(TYPE_TRAP) and c:IsType(TYPE_CONTINUOUS)
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local g=Duel.GetMatchingGroup(s.trapfilter,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,nil)
	local ct=g:GetClassCount(Card.GetCode)
	if ct>1 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EXTRA_ATTACK)
		e1:SetValue(ct-1)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		c:RegisterEffect(e1)
	end
end

function s.plfilter(c,tp)
	return c:IsSetCard(SET_ARGOSTARS) and c:IsType(TYPE_TRAP) and c:IsType(TYPE_CONTINUOUS)
		and not c:IsForbidden() and c:CheckUniqueOnField(tp)
end
function s.plcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local ct=c:GetOverlayCount()
	if chk==0 then return ct>0 and c:CheckRemoveOverlayCard(tp,ct,REASON_COST) end
	c:RemoveOverlayCard(tp,ct,ct,REASON_COST)
	e:SetLabel(ct)
end
function s.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.plfilter,tp,LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil,tp) end
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	local maxct=math.min(ft,e:GetLabel())
	if maxct<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.plfilter),tp,LOCATION_HAND+LOCATION_GRAVE+LOCATION_REMOVED,0,1,maxct,nil,tp)
	for tc in aux.Next(g) do
		Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true)
	end
end
