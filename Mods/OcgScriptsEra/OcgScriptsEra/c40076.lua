--惑乱魔フレシア / Wakuranma Rafflesia
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,s.mfilter,4,2,nil,nil,99)
	--① Marked opponent monsters forced to Attack Position and lose 200 ATK per mark
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_SET_POSITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(0,LOCATION_MZONE)
	e1:SetTarget(s.mktg)
	e1:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e1)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_FIELD)
	e1b:SetCode(EFFECT_UPDATE_ATTACK)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetTargetRange(0,LOCATION_MZONE)
	e1b:SetTarget(s.mktg)
	e1b:SetValue(s.atkval)
	c:RegisterEffect(e1b)
	--② Immune with Xyz Material; outside Battle Phase other Wakuranma untargetable & indestructible
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCode(EFFECT_IMMUNE_EFFECT)
	e2:SetCondition(s.immcon)
	e2:SetValue(s.efilter)
	c:RegisterEffect(e2)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_FIELD)
	e2b:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e2b:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e2b:SetRange(LOCATION_MZONE)
	e2b:SetTargetRange(LOCATION_MZONE,0)
	e2b:SetCondition(s.protcon)
	e2b:SetTarget(s.prottg)
	e2b:SetValue(aux.tgoval)
	c:RegisterEffect(e2b)
	local e2c=e2b:Clone()
	e2c:SetCode(EFFECT_INDESTRUCTIBLE_EFFECT)
	e2c:SetValue(aux.indoval)
	c:RegisterEffect(e2c)
	--③ Opponent turn Quick: detach 1; stamp all opponent monsters & force attack
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id)
	e3:SetHintTiming(0,TIMING_MAIN_END+TIMING_BATTLE_START)
	e3:SetCondition(s.scentcon)
	e3:SetCost(s.detcost)
	e3:SetTarget(s.scenttg)
	e3:SetOperation(s.scentop)
	c:RegisterEffect(e3)
	--④ Attacked: detach 1; debuff attacker by total Wakuranma ATK, mark, Defense (or conquered)
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(id,1))
	e4:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_POSITION+CATEGORY_EQUIP)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e4:SetCode(EVENT_BE_BATTLE_TARGET)
	e4:SetCondition(s.btcon)
	e4:SetCost(s.detcost)
	e4:SetOperation(s.btop)
	c:RegisterEffect(e4)
end
function s.mfilter(c)
	return c:IsSetCard(0x108a) or c:IsSetCard(SET_WAKURANMA)
end
function s.mktg(e,c)
	return c:IsFaceup() and Era.Wakuranma.HasAny(c)
end
function s.atkval(e,c)
	return -200*Era.Wakuranma.Count(c)
end
function s.immcon(e)
	return e:GetHandler():GetOverlayCount()>0
end
function s.efilter(e,te)
	return te:GetOwnerPlayer()~=e:GetHandlerPlayer()
end
function s.protcon(e)
	local ph=Duel.GetCurrentPhase()
	return not (ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE)
end
function s.prottg(e,c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA) and not c:IsCode(id)
end
function s.detcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.scentcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()~=tp
end
function s.scenttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
end
function s.scentop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		Era.Wakuranma.AddBit(tc,10)
	end
	Era.Trigger(c,"scent",g,0,c,tp)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_MUST_ATTACK)
	e1:SetTargetRange(0,LOCATION_MZONE)
	e1:SetTarget(s.mktg)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end
function s.btcon(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	return a and a:IsControler(1-tp) and Duel.GetAttackTarget()==e:GetHandler()
end
function s.wakfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA)
end
function s.btop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	if not a or not a:IsRelateToBattle() or not a:IsFaceup() then return end
	local wg=Duel.GetMatchingGroup(s.wakfilter,tp,LOCATION_MZONE,0,nil)
	local sumAtk=wg:GetSum(Card.GetAttack)
	local myDef=math.max(0,c:GetDefense())
	local aAtk=a:GetAttack()
	local wcnt=#wg>=2 and 2 or 1
	if Era.HasPenis(a) and aAtk>(myDef+sumAtk) then
		if c:GetOverlayCount()>0 then c:RemoveOverlayCard(tp,1,1,REASON_EFFECT) end
		local eq=Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 and 1 or 0
		Era.Trigger(c,"conquered",c,eq,a,tp)
		Era.Wakuranma.EquipMeatArmor(c,a,1-tp)
		local wg2=Duel.GetMatchingGroup(s.wakfilter,tp,LOCATION_MZONE,0,nil)
		for tc in aux.Next(wg2) do
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_SET_ATTACK_FINAL)
			e1:SetValue(0)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=e1:Clone()
			e2:SetCode(EFFECT_SET_DEFENSE_FINAL)
			tc:RegisterEffect(e2)
		end
	else
		if Era.Gender(a)==ERA_GENDER_FEMALE then
			Era.Trigger(c,"trap_f",a,wcnt,c,tp)
		elseif Era.HasPenis(a) then
			Era.Trigger(c,"trap_m",a,wcnt,c,tp)
		end
		if sumAtk>0 then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_UPDATE_ATTACK)
			e1:SetValue(-sumAtk)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			a:RegisterEffect(e1)
		end
	end
	if c:IsRelateToEffect(e) and c:IsLocation(LOCATION_MZONE) and not c:IsDefensePos() then
		Duel.ChangePosition(c,POS_FACEUP_DEFENSE)
	end
	Era.Wakuranma.AddBit(a,10)
end
