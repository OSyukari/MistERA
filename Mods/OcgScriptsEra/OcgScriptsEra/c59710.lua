--合わせ絵の淫画 / 合绘的淫画 / Composite Painting
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,s.mat1,s.mat2,true)
	--① Record female Fusion Material and copy its name/identity on Fusion Summon
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_MATERIAL_CHECK)
	e0:SetValue(s.matcheck)
	c:RegisterEffect(e0)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetCondition(s.copycon)
	e1:SetOperation(s.copyop)
	e1:SetLabelObject(e0)
	c:RegisterEffect(e1)
	--② Gains 800 ATK per distinct female card on field and in GYs
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetRange(LOCATION_MZONE)
	e2:SetValue(s.atkval)
	c:RegisterEffect(e2)
	--③ Sent from field to GY: Set up to 2 "Painting" Spells/Traps from GY/banished
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_TO_GRAVE)
	e3:SetCountLimit(1,id+200000)
	e3:SetCondition(s.setcon)
	e3:SetTarget(s.settg)
	e3:SetOperation(s.setop)
	c:RegisterEffect(e3)
	--End Phase reaction on copied female identity
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(s.reactcon)
	e4:SetOperation(s.reactop)
	c:RegisterEffect(e4)
end
function s.mat1(tc)
	return tc:IsFusionSetCard(SET_ERA_PAINTING)
end
function s.mat2(tc)
	return Era.IsFemale(tc)
end
function s.ApplyCopy(c,name,origin,owner)
	if not c or not name or name<=0 then return end
	local reset=RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE
	Era.SetOrigin(c,origin or name,owner or c:GetOwner(),reset)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_ADD_CODE)
	e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e:SetValue(name)
	e:SetReset(reset)
	c:RegisterEffect(e)
	Era.Trigger(c,"paint_over",c)
end
function s.matcheck(e,c)
	local g=c:GetMaterial()
	if not g or #g==0 then
		e:SetLabel(0)
		e:SetLabelObject(nil)
		return
	end
	local pick=nil
	for tc in aux.Next(g) do
		if Era.IsFemale(tc) then
			if not tc:IsFusionSetCard(SET_ERA_PAINTING) then
				pick=tc
				break
			elseif not pick then
				pick=tc
			end
		end
	end
	if pick then
		e:SetLabel(pick:GetCode())
		e:SetLabelObject(pick)
	else
		e:SetLabel(0)
		e:SetLabelObject(nil)
	end
end
function s.copycon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsSummonType(SUMMON_TYPE_FUSION) and Era.OriginCode(c)==id
end
function s.copyop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local me=e:GetLabelObject()
	if not me then return end
	local name=me:GetLabel()
	local tc=me:GetLabelObject()
	if name and name>0 and tc then
		s.ApplyCopy(c,name,Era.OriginCode(tc),Era.OriginOwner(tc))
	end
end
function s.femfilter(tc)
	return (not tc:IsLocation(LOCATION_MZONE) or tc:IsFaceup()) and Era.IsFemale(tc)
end
function s.atkval(e,c)
	local g=Duel.GetMatchingGroup(s.femfilter,e:GetHandlerPlayer(),LOCATION_MZONE+LOCATION_GRAVE,LOCATION_MZONE+LOCATION_GRAVE,nil)
	return g:GetClassCount(Card.GetCode)*800
end
function s.setcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPreviousLocation(LOCATION_ONFIELD)
end
function s.setfilter(tc)
	return tc:IsSetCard(SET_ERA_PAINTING) and tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsSSetable()
		and (tc:IsLocation(LOCATION_GRAVE) or tc:IsFaceup())
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.setfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil) end
end
function s.setop(e,tp,eg,ep,ev,re,r,rp)
	local ft=math.min(2,Duel.GetLocationCount(tp,LOCATION_SZONE))
	if ft<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.setfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,ft,nil)
	if #g>0 then
		Duel.SSet(tp,g)
	end
end
function s.reactcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsFaceup() and Era.OriginCode(c)~=id
end
function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"reaction",c,100)
end
