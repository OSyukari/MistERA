--ゴブリン・アルファ (Goblin Alpha)
function c59650.initial_effect(c)
	c:EnableReviveLimit()
	--Cannot be Fusion Summoned
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(aux.FALSE)
	c:RegisterEffect(e0)
	--① Your Battle Phase (HOPT): send 1 Goblin you control to GY, SS this from Extra Deck & equip 1 non-Goblin female on field
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON+CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_EXTRA)
	e1:SetCountLimit(1,59650)
	e1:SetCondition(c59650.spcon)
	e1:SetTarget(c59650.sptg)
	e1:SetOperation(c59650.spop)
	c:RegisterEffect(e1)
	--② All female monsters become Defense Position; Goblins attacking a Defense monster inflict battle damage = their ATK
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_SET_POSITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e2:SetTarget(c59650.postg)
	e2:SetValue(POS_FACEUP_DEFENSE)
	c:RegisterEffect(e2)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2b:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2b:SetRange(LOCATION_MZONE)
	e2b:SetCondition(c59650.damcon)
	e2b:SetOperation(c59650.damop)
	c:RegisterEffect(e2b)
	--③ Opponent's End Phase (HOPT): if you control a non-Goblin female card, add 1 Goblin monster from Deck/GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,59650+100)
	e3:SetCondition(c59650.thcon)
	e3:SetTarget(c59650.thtg)
	e3:SetOperation(c59650.thop)
	c:RegisterEffect(e3)
	--End Phase: resolve this Alpha's captives before the field reaction.
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(c59650.stenchop)
	c:RegisterEffect(e4)
end
function c59650.stenchop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	for fc in aux.Next(c:GetEquipGroup()) do
		if (fc:GetOriginalType()&TYPE_MONSTER)~=0 and Era.FemaleFilter(fc) then
			Era.Trigger(c,"equip",fc)
		end
	end
	local g=Duel.GetMatchingGroup(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	for fc in aux.Next(g) do
		Era.Trigger(c,"stench",fc)
	end
end
function c59650.gobfilter(c,tp,sc)
	return c:IsFaceup() and Era.IsGoblin(c) and c:IsAbleToGrave()
		and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function c59650.femfilter(c)
	return Era.FemaleFilter(c) and not Era.IsGoblin(c)
end
function c59650.spcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetTurnPlayer()==tp and ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end
function c59650.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanBeSpecialSummoned(e,0,tp,true,false)
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c59650.gobfilter,tp,LOCATION_MZONE,0,1,nil,tp,c)
		and Duel.IsExistingMatchingCard(c59650.femfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,PLAYER_ALL,LOCATION_MZONE)
end
function c59650.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g1=Duel.SelectMatchingCard(tp,c59650.gobfilter,tp,LOCATION_MZONE,0,1,1,nil,tp,c)
	local gc=g1:GetFirst()
	if not gc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local g2=Duel.SelectMatchingCard(tp,c59650.femfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,gc)
	local fc=g2:GetFirst()
	if not fc then return end
	if Duel.SendtoGrave(gc,REASON_EFFECT)>0 and Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)>0 then
		c:CompleteProcedure()
		if fc:IsLocation(LOCATION_MZONE) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
			if Duel.Equip(tp,fc,c,false) then
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetProperty(EFFECT_FLAG_OWNER_RELATE)
				e1:SetCode(EFFECT_EQUIP_LIMIT)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				e1:SetValue(c59650.eqlimit)
				fc:RegisterEffect(e1)
				--G1: separate narration-only summon notice (JP L207) from End Phase equip reaction (JP L231-232).
				Era.Trigger(c,"summon",fc)
			end
		end
	end
end
function c59650.eqlimit(e,c)
	return e:GetOwner()==c
end
function c59650.postg(e,c)
	return Era.FemaleFilter(c)
end
function c59650.damcon(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	return a and a:IsControler(tp) and Era.IsGoblin(a) and d and d:IsDefensePos()
end
function c59650.damop(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	if a and a:GetAttack()>0 then
		Duel.Damage(1-tp,a:GetAttack(),REASON_BATTLE)
		if d and Era.FemaleFilter(d) and Era.HasPenis(a) then Era.Trigger(e:GetHandler(),"attack",d,0,a) end
	end
end
function c59650.ctrlfem(c)
	return c:IsFaceup() and Era.IsFemale(c) and not Era.IsGoblin(c)
end
function c59650.thcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp
		and Duel.IsExistingMatchingCard(c59650.ctrlfem,tp,LOCATION_ONFIELD,0,1,nil)
end
function c59650.thfilter(c)
	return Era.IsGoblin(c) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function c59650.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c59650.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function c59650.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59650.thfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
