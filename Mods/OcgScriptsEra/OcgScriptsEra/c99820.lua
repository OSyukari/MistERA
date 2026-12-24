--トラップトリック・ネストホール (Traptrick Nesthole)
local s,id=GetID()
function s.initial_effect(c)
	--① Place 2 "Trap Hole" monsters from Deck face-up in S&T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--Can be activated from hand while controlling Traptrix Atrax (55428242)
	local e1h=Effect.CreateEffect(c)
	e1h:SetType(EFFECT_TYPE_SINGLE)
	e1h:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	e1h:SetCondition(s.handcon)
	c:RegisterEffect(e1h)
	--② End Phase in GY (if ① not activated this turn): place up to 2 "Trap Hole" monsters from GY face-up in S&T Zone
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100)
	e2:SetCondition(s.gycon)
	e2:SetTarget(s.gytg)
	e2:SetOperation(s.gyop)
	c:RegisterEffect(e2)
	--③ While in GY, all monsters in both GYs are treated as "Traptrix"
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_ADD_SETCODE)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetTargetRange(LOCATION_GRAVE,LOCATION_GRAVE)
	e3:SetTarget(aux.TargetBoolFunction(Card.IsType,TYPE_MONSTER))
	e3:SetValue(SET_TRAPTRIX)
	c:RegisterEffect(e3)
end
function s.handcon(e)
	return Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and c:IsCode(55428242) end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end
function s.placefilter(c)
	return c:IsSetCard(SET_TRAP_HOLE) and c:IsType(TYPE_MONSTER) and not c:IsForbidden()
end
function s.put_szone(hc,tc,tp)
	if tc and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(hc)
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_TRAP+TYPE_CONTINUOUS)
		tc:RegisterEffect(e1)
	end
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if e:GetHandler():IsLocation(LOCATION_HAND) then ft=ft-1 end
	if chk==0 then return ft>=2
		and Duel.IsExistingMatchingCard(s.placefilter,tp,LOCATION_DECK,0,2,nil) end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if ft<=0 then return end
	local ct=math.min(2,ft)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,s.placefilter,tp,LOCATION_DECK,0,ct,ct,nil)
	for tc in aux.Next(g) do
		s.put_szone(e:GetHandler(),tc,tp)
	end
end
function s.gycon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFlagEffect(tp,id)==0
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.placefilter,tp,LOCATION_GRAVE,0,1,nil) end
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if ft<=0 then return end
	local maxct=math.min(2,ft)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,s.placefilter,tp,LOCATION_GRAVE,0,1,maxct,nil)
	for tc in aux.Next(g) do
		s.put_szone(e:GetHandler(),tc,tp)
	end
end
