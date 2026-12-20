--99636 嫔镇吼了 (Pinzhen Roar)
local s,id=GetID()
function s.initial_effect(c)
	--Can be activated the turn it was Set while you control face-up "Pinzhen Pot" (99635)
	local es=Effect.CreateEffect(c)
	es:SetType(EFFECT_TYPE_SINGLE)
	es:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
	es:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	es:SetCondition(function(e) return Era.PinzhenHasFaceupPot(e:GetHandlerPlayer()) end)
	c:RegisterEffect(es)
	--① HOPT: negate monster effect with original ATK <= highest ATK among your "Pinzhen" Xyz -> gain 1000 LP (+ recover Stamina/Energy)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_NEGATE+CATEGORY_RECOVER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_CHAINING)
	e1:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.negcon)
	e1:SetTarget(s.negtg)
	e1:SetOperation(s.negop)
	c:RegisterEffect(e1)
	--② HOPT own Main Phase, if your card(s) on field is destroyed while in GY: Set 1 "Pinzhen Roar" from GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_DESTROYED)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.setcon)
	e2:SetTarget(s.settg)
	e2:SetOperation(s.setop)
	c:RegisterEffect(e2)
end

function s.xyzfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_PINZHEN) and c:IsType(TYPE_XYZ)
end
function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	if not (re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)) then return false end
	local g=Duel.GetMatchingGroup(s.xyzfilter,tp,LOCATION_MZONE,0,nil)
	if #g==0 then return false end
	local maxAtk=0
	for tc in aux.Next(g) do
		local a=tc:GetAttack()
		if a>maxAtk then maxAtk=a end
	end
	local rc=re:GetHandler()
	if not rc then return false end
	return rc:GetBaseAttack()<=maxAtk
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,1000)
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local rc=re:GetHandler()
	if Duel.NegateActivation(ev) then
		Duel.Recover(tp,1000,REASON_EFFECT)
		Era.Trigger(c,"negate",rc,0,c)
	end
end

function s.desfilter(c,tp)
	return c:IsPreviousControler(tp) and c:IsPreviousLocation(LOCATION_ONFIELD) and c:IsReason(REASON_BATTLE+REASON_EFFECT)
end
function s.setcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetTurnPlayer()==tp and (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
		and eg:IsExists(s.desfilter,1,nil,tp)
end
function s.setfilter(c)
	return c:IsCode(id) and c:IsSSetable()
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.setfilter,tp,LOCATION_GRAVE,0,1,nil) end
end
function s.setop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local sc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.setfilter),tp,LOCATION_GRAVE,0,1,1,nil):GetFirst()
	if sc then Duel.SSet(tp,sc) end
end
