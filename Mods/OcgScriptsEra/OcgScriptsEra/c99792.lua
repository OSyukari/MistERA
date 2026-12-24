--汚染する憑依霊 / Corrupting Possession Ghost
local s,id=GetID()
local COUNTER_POLLUTION=COUNTER_POLLUTION or 0x1e09

function s.initial_effect(c)
	c:EnableCounterPermit(COUNTER_POLLUTION,LOCATION_SZONE)
	c:SetCounterLimit(COUNTER_POLLUTION,3)
	--Can be activated from hand while "Possession Hunting Ground" is face-up in your Field Zone
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	e0:SetCondition(s.handcon)
	c:RegisterEffect(e0)
	--① Equip to 1 opponent's face-up female monster and take control of it
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_EQUIP+CATEGORY_CONTROL)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.cost)
	e1:SetTarget(s.target)
	e1:SetOperation(s.operation)
	c:RegisterEffect(e1)
	--Control while equipped
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_EQUIP)
	e2:SetCode(EFFECT_SET_CONTROL)
	e2:SetValue(s.ctval)
	c:RegisterEffect(e2)
	--② Equipped monster gains 500 ATK per Pollution Counter; while <= 2 counters, cannot attack and effects negated
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_EQUIP)
	e3:SetCode(EFFECT_UPDATE_ATTACK)
	e3:SetValue(s.atkval)
	c:RegisterEffect(e3)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_EQUIP)
	e4:SetCode(EFFECT_CANNOT_ATTACK_ANNOUNCE)
	e4:SetCondition(s.lockcon)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_EQUIP)
	e5:SetCode(EFFECT_DISABLE)
	e5:SetCondition(s.lockcon)
	c:RegisterEffect(e5)
	--③ During either player's End Phase: place 1 Pollution Counter on this card (max. 3) + stage sex event
	local e6=Effect.CreateEffect(c)
	e6:SetCategory(CATEGORY_COUNTER)
	e6:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e6:SetCode(EVENT_PHASE+PHASE_END)
	e6:SetRange(LOCATION_SZONE)
	e6:SetCountLimit(1,id+100000)
	e6:SetCondition(s.ctcon)
	e6:SetTarget(s.cttg)
	e6:SetOperation(s.ctop)
	c:RegisterEffect(e6)
	--Hidden attack-declaration harassment (JP 99792 L261-285): intense full-body caress vs female monster or female opponent duelist
	local e7=Effect.CreateEffect(c)
	e7:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e7:SetCode(EVENT_ATTACK_ANNOUNCE)
	e7:SetRange(LOCATION_SZONE)
	e7:SetCondition(s.atkcon)
	e7:SetOperation(s.atkop)
	c:RegisterEffect(e7)
end

function s.handcon(e)
	return Duel.IsExistingMatchingCard(function(tc)
		return tc:IsFaceup() and tc:IsCode(79790)
	end,e:GetHandlerPlayer(),LOCATION_FZONE,0,1,nil)
end

function s.ctval(e,c)
	return e:GetHandlerPlayer()
end

function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local c=e:GetHandler()
	local cid=Duel.GetChainInfo(0,CHAININFO_CHAIN_ID)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_REMAIN_FIELD)
	e1:SetProperty(EFFECT_FLAG_OATH)
	e1:SetReset(RESET_CHAIN)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_CHAIN_DISABLED)
	e2:SetOperation(function(_,_,_,_,ev_ev)
		if Duel.GetChainInfo(ev_ev,CHAININFO_CHAIN_ID)==cid then
			c:CancelToGrave(false)
		end
	end)
	e2:SetReset(RESET_CHAIN)
	Duel.RegisterEffect(e2,tp)
end

function s.eqfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsControlerCanBeChanged()
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and s.eqfilter(chkc) end
	if chk==0 then return e:IsHasType(EFFECT_TYPE_ACTIVATE)
		and Duel.IsExistingTarget(s.eqfilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectTarget(tp,s.eqfilter,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,g,1,0,0)
end

function s.operation(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsLocation(LOCATION_SZONE) or not c:IsRelateToEffect(e) or c:IsStatus(STATUS_LEAVE_CONFIRMED) then return end
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() and tc:IsControler(1-tp)
		and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.Equip(tp,c,tc) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EQUIP_LIMIT)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetValue(function(_,ec) return ec==tc end)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e1)
	else
		c:CancelToGrave(false)
	end
end

function s.atkval(e,c)
	return e:GetHandler():GetCounter(COUNTER_POLLUTION)*500
end

function s.lockcon(e)
	return e:GetHandler():GetCounter(COUNTER_POLLUTION)<=2
end

function s.ctcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsFaceup() and c:GetCounter(COUNTER_POLLUTION)<3
end

function s.cttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,1,0,COUNTER_POLLUTION)
end

function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() or c:GetCounter(COUNTER_POLLUTION)>=3 then return end
	if c:AddCounter(COUNTER_POLLUTION,1) then
		local cnt=c:GetCounter(COUNTER_POLLUTION)
		local ec=c:GetEquipTarget()
		if ec and cnt>=1 and cnt<=3 then
			Era.Trigger(c,"endPhase_"..cnt,ec,cnt,ec)
		end
	end
end

function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if not ec or not c:IsFaceup() or Duel.GetTurnPlayer()~=tp or Duel.GetAttacker()~=ec then return false end
	local bc=Duel.GetAttackTarget()
	if bc then return bc:IsFaceup() and Era.IsFemale(bc) end
	return Era.IsFemaleOpponentDuelist(tp)
end

function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if not ec then return end
	local bc=Duel.GetAttackTarget()
	if bc then
		Era.Trigger(c,"attack",bc,300,ec)
	else
		Era.Trigger(c,"attack_direct",nil,300,ec)
	end
end
