--39623 堕落傭兵タイダー (Corrupted Mercenary Taida)
local s,id=GetID()
function s.initial_effect(c)
	--① Main Phase: if opponent does not control this name, SS self from hand to opponent's field in Attack Position
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Cannot be used as Fusion/Synchro/Xyz/Link material, and cannot attack the turn it is Special Summoned
	for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}) do
		local em=Effect.CreateEffect(c)
		em:SetType(EFFECT_TYPE_SINGLE)
		em:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		em:SetCode(code)
		em:SetValue(1)
		c:RegisterEffect(em)
	end
	local ea=Effect.CreateEffect(c)
	ea:SetType(EFFECT_TYPE_SINGLE)
	ea:SetCode(EFFECT_CANNOT_ATTACK)
	ea:SetCondition(function(e) return e:GetHandler():IsStatus(STATUS_SPSUMMON_TURN) end)
	c:RegisterEffect(ea)
	--③ End Phase (mandatory): +500 ATK, toss a coin; if tails, skip penalty payer's next Battle Phase
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_COIN)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(function(e,tp) return Duel.GetTurnPlayer()==tp end)
	e3:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return true end
		Duel.SetOperationInfo(0,CATEGORY_COIN,nil,0,tp,1)
	end)
	e3:SetOperation(s.epop)
	c:RegisterEffect(e3)
end
s.toss_coin=true

function s.spcon(e,tp)
	return not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(id) end,tp,0,LOCATION_MZONE,1,nil)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)>0 then
		Duel.SpecialSummon(c,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)
	end
end

function s.epop(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local repeats=Duel.IsExistingMatchingCard(function(tc)
		return tc:IsFaceup() and tc:IsCode(79871) and not tc:IsDisabled()
	end,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) and 2 or 1
	for i=1,repeats do
		if c:IsFaceup() and c:IsLocation(LOCATION_MZONE) then
			local atk=Effect.CreateEffect(c)
			atk:SetType(EFFECT_TYPE_SINGLE)
			atk:SetCode(EFFECT_UPDATE_ATTACK)
			atk:SetValue(500)
			atk:SetReset(RESET_EVENT+RESETS_STANDARD_DISABLE)
			c:RegisterEffect(atk)
		end
		local hasContract=Duel.IsExistingMatchingCard(function(tc)
			return tc:IsFaceup() and tc:IsCode(79870) and not tc:IsDisabled()
		end,tp,LOCATION_SZONE,0,1,nil)
		local victim=hasContract and (1-tp) or tp
		if Duel.TossCoin(tp,1)==0 then
			Era.Trigger(c,"endPhase",nil,0,c,victim)
			local sk=Effect.CreateEffect(c)
			sk:SetType(EFFECT_TYPE_FIELD)
			sk:SetCode(EFFECT_SKIP_BP)
			sk:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
			sk:SetTargetRange(1,0)
			if Duel.GetTurnPlayer()==victim then
				sk:SetLabel(Duel.GetTurnCount())
				sk:SetCondition(function(eff) return Duel.GetTurnCount()~=eff:GetLabel() end)
				sk:SetReset(RESET_PHASE+PHASE_END+RESET_SELF_TURN,2)
			else
				sk:SetReset(RESET_PHASE+PHASE_END+RESET_SELF_TURN,1)
			end
			Duel.RegisterEffect(sk,victim)
		end
	end
end
