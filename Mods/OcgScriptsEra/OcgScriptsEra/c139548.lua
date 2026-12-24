-- Yougan❤Arm (139548)
-- JP 39547_幼玩の幼火.ERB (@CARD_139548)
local s,id=GetID()

local function is_female_duelist(p)
	local code=Era.DuelistCode(p)
	if code<=0 then return false end
	local g=EraGenderTable and EraGenderTable[code]
	return g==ERA_GENDER_FEMALE
end

function s.initial_effect(c)
	-- ① Unaffected by card effects, cannot be Tributed/used as material, cannot attack normally, controller cannot activate Spell/Trap Cards
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE)
	e0:SetCode(EFFECT_IMMUNE_EFFECT)
	e0:SetRange(LOCATION_MZONE)
	e0:SetValue(function(e,te) return te:GetOwner()~=e:GetOwner() and not te:GetOwner():IsCode(139547) end)
	c:RegisterEffect(e0)
	for _,code in ipairs({
		EFFECT_UNRELEASABLE_SUM,EFFECT_UNRELEASABLE_NONSUM,
		EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
		EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL
	}) do
		local el=Effect.CreateEffect(c)
		el:SetType(EFFECT_TYPE_SINGLE)
		el:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE)
		el:SetCode(code)
		el:SetRange(LOCATION_MZONE)
		el:SetValue(1)
		c:RegisterEffect(el)
	end
	local noatk=Effect.CreateEffect(c)
	noatk:SetType(EFFECT_TYPE_SINGLE)
	noatk:SetCode(EFFECT_CANNOT_ATTACK)
	noatk:SetCondition(function(e) return e:GetHandler():GetFlagEffect(id)==0 end)
	c:RegisterEffect(noatk)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_ACTIVATE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(1,0)
	e1:SetValue(function(e,re) return re:IsHasType(EFFECT_TYPE_ACTIVATE) end)
	c:RegisterEffect(e1)
	-- ② Your Battle Phase (HOPT): Discard 1 Monster; this turn can attack in Defense Position and inflicts piercing
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.atkcon)
	e2:SetCost(s.atkcost)
	e2:SetOperation(s.atkop)
	c:RegisterEffect(e2)
	-- ③ End Phase (HOPT): Take 500 damage, then add 1 card from your GY to your hand
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_DAMAGE+CATEGORY_TOHAND)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+100000)
	e3:SetTarget(s.endtg)
	e3:SetOperation(s.endop)
	c:RegisterEffect(e3)
end

function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetTurnPlayer()==tp and ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end

function s.atkcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(function(tc) return tc:IsType(TYPE_MONSTER) and tc:IsDiscardable() end,tp,LOCATION_HAND,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD)
	local g=Duel.SelectMatchingCard(tp,function(tc) return tc:IsType(TYPE_MONSTER) and tc:IsDiscardable() end,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST+REASON_DISCARD)
end

function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not (c:IsRelateToEffect(e) and c:IsFaceup()) then return end
	if Era.DuelistCode(tp)>0 then
		Era.Trigger(c,"atk_arm",nil,0,nil,tp,0)
	end
	c:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,0,1)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_DEFENSE_ATTACK)
	e1:SetValue(1)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_PIERCE)
	e2:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	c:RegisterEffect(e2)
end

function s.endtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,tp,500)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_GRAVE)
end

function s.endop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Era.DuelistCode(tp)>0 then
		Era.Trigger(c,"end_arm",nil,0,nil,tp,0)
	end
	Duel.Damage(tp,500,REASON_EFFECT)
	if Duel.IsExistingMatchingCard(Card.IsAbleToHand,tp,LOCATION_GRAVE,0,1,nil) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,Card.IsAbleToHand,tp,LOCATION_GRAVE,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	end
	if Duel.GetLP(tp)<=0 and Era.DuelistCode(tp)>0 then
		local core=Duel.GetFirstMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(139547) end,tp,LOCATION_MZONE,0,nil)
		if core then
			Era.Trigger(core,is_female_duelist(tp) and "finish_f" or "finish_m",nil,0,nil,tp,0)
		end
	end
end
