-- Succubus Magic Coffin of Exhaustion (99626)
local s,id=GetID()
local SET_SUCCUBUS_GIRL=SET_SUCCUBUS_GIRL or 0xe77
local NECTAR_ID=159850

function s.initial_effect(c)
	-- ① Target 1 Succubus Girl monster you control; banish it until End Phase, opponent's monsters cannot direct attack this turn; during End Phase lose 1000 LP and generate 3 Sage's Nectar
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetCurrentPhase()~=PHASE_END
end
function s.sgmon(c)
	return c:IsFaceup() and c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsAbleToRemove()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.sgmon(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.sgmon,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,s.sgmon,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,1,0,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) then return end
	Era.Trigger(c,"coffin_start",tc,0,tc,tp)
	if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT+REASON_TEMPORARY)>0 then
		tc:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,0,1)
		local er=Effect.CreateEffect(c)
		er:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		er:SetCode(EVENT_PHASE+PHASE_END)
		er:SetCountLimit(1)
		er:SetLabelObject(tc)
		er:SetCondition(s.retcon)
		er:SetOperation(s.retop)
		er:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(er,tp)
		-- Opponent's monsters cannot attack directly this turn
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_FIELD)
		e1:SetCode(EFFECT_CANNOT_DIRECT_ATTACK)
		e1:SetTargetRange(0,LOCATION_MZONE)
		e1:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e1,tp)
		-- End Phase: lose 1000 LP and generate 3 Sage's Nectar
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		e2:SetCode(EVENT_PHASE+PHASE_END)
		e2:SetCountLimit(1)
		e2:SetOperation(s.epop)
		e2:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e2,tp)
	end
end
function s.retcon(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetLabelObject()
	return tc and tc:GetFlagEffect(id)>0
end
function s.retop(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetLabelObject()
	if tc and Duel.GetLocationCount(tc:GetPreviousControler(),LOCATION_MZONE)>0 then
		Duel.ReturnToField(tc)
	end
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"coffin_end",nil,0,c,tp)
	if Duel.GetFlagEffect(tp,79905)==0 then
		Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-1000))
	end
	for i=1,3 do
		local tok=Duel.CreateToken(tp,NECTAR_ID)
		Duel.SendtoGrave(tok,REASON_EFFECT)
	end
end
