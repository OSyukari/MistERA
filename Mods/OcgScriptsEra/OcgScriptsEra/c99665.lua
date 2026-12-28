--ィークギア・プリズナーコンテナ (MadMachine Prisoner Container)
function c99665.initial_effect(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--Activate (Continuous Trap)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--① Quick (HOPT): banish 1 Female from either GY -> +2 Aphrodisiac Counters & effect-destruction immunity on 1 MadMachine you control
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(99665,0))
	e1:SetCategory(CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(1,99665)
	e1:SetCost(c99665.shcost)
	e1:SetTarget(c99665.shtg)
	e1:SetOperation(c99665.shop)
	c:RegisterEffect(e1)
	--② Opp Battle Phase when a MadMachine battles (HOPT): +1 Aphrodisiac Counter & once battle/effect indestructible
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(99665,1))
	e2:SetCategory(CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,99665+100)
	e2:SetCondition(c99665.prcon)
	e2:SetOperation(c99665.prop)
	c:RegisterEffect(e2)
	--③ Your Main Phase from hand (HOPT): send self to GY -> mill 1 Female from either Deck (EX lock MadMachine)
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOGRAVE)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_HAND)
	e3:SetCountLimit(1,99665+200)
	e3:SetCost(c99665.millcost)
	e3:SetTarget(c99665.milltg)
	e3:SetOperation(c99665.millop)
	c:RegisterEffect(e3)
	--④ Your End Phase: generate random MC Spell (79840-79848) into opponent's hand
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(99665,3))
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(function(e,tp) return Duel.GetTurnPlayer()==tp end)
	e4:SetOperation(function(e,tp) Era.GenerateMC(tp,e:GetHandler()) end)
	c:RegisterEffect(e4)
end
function c99665.rmfem(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToRemoveAsCost()
end
function c99665.mmfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE)
end
function c99665.shcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c99665.rmfem,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,c99665.rmfem,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil)
	-- JP L175–181. The cost is paid even when the protection later fails.
	local tc=g:GetFirst()
	if tc and Duel.Remove(tc,POS_FACEUP,REASON_COST)>0 then
		local c=e:GetHandler()
		Era.Trigger(c,"box",tc,0,Era.MadMachineDoer(tp,c,tc),tp)
	end
end
function c99665.shtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and c99665.mmfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(c99665.mmfilter,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,c99665.mmfilter,tp,LOCATION_MZONE,0,1,1,nil)
end
function c99665.shop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	local doer=Era.MadMachineDoer(tp,c,tc)
	Era.AddAphrodisiacCounter(tc,c,2,doer)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e1:SetValue(1)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e1)
end
function c99665.prcon(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetTurnPlayer()==tp then return false end
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	return (a and a:IsControler(tp) and a:IsSetCard(SET_MAD_MACHINE))
		or (d and d:IsControler(tp) and d:IsSetCard(SET_MAD_MACHINE))
end
function c99665.prop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	local tc=(d and d:IsControler(tp) and d:IsSetCard(SET_MAD_MACHINE)) and d or a
	if not tc or not tc:IsRelateToBattle() or not tc:IsFaceup() then return end
	-- JP L210–220. MM12 belongs to the protected combatant before the battle counter.
	local doer=Era.MadMachineDoer(tp,c,tc)
	Era.Trigger(c,"shield",tc,tc:GetCounter(COUNTER_APHRODISIAC),doer,tp)
	Era.AddAphrodisiacCounter(tc,c,1,doer)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	e1:SetCountLimit(1)
	e1:SetValue(function(eff,re,r,rp) return (r&(REASON_BATTLE+REASON_EFFECT))~=0 end)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	tc:RegisterEffect(e1)
end
function c99665.millcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
end
function c99665.tgfem(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToGrave()
end
function c99665.milltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c99665.tgfem,tp,LOCATION_DECK,LOCATION_DECK,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,PLAYER_ALL,LOCATION_DECK)
end
function c99665.millop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.RestrictExtraToMadMachine(c,tp)
	local g=Duel.GetMatchingGroup(c99665.tgfem,tp,LOCATION_DECK,LOCATION_DECK,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 then
		Era.Trigger(c,"mill",tc,0,Era.MadMachineDoer(tp,c))
	end
end
