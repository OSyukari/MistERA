--Double Up★Challenge (eraOCG2 99674)
local s,id=c99674,99674
function s.initial_effect(c)
	--① OPT Main Phase: if you control a Ki-sikil or Lil-la monster, choose Ki-sikil / Lil-la / both, roll 1 die & toss 1 coin
	-- Heads + die>=3 OR Tails + die>=5: satisfy chosen twin(s) (permanent OPT pass for Live☆Win coin/dice)
	-- Heads + die>=5: drained -> take 1000 damage
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DICE+CATEGORY_COIN+CATEGORY_DAMAGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMING_MAIN_END)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.con)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
end
function s.kifilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_KISIKIL)
end
function s.lilfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_LILLA)
end
function s.con(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	if ph~=PHASE_MAIN1 and ph~=PHASE_MAIN2 then return false end
	return Duel.IsExistingMatchingCard(s.kifilter,tp,LOCATION_MZONE,0,1,nil)
		or Duel.IsExistingMatchingCard(s.lilfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DICE,nil,0,tp,1)
	Duel.SetOperationInfo(0,CATEGORY_COIN,nil,0,tp,1)
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local kiCard=Duel.GetFirstMatchingCard(s.kifilter,tp,LOCATION_MZONE,0,nil)
	local lilCard=Duel.GetFirstMatchingCard(s.lilfilter,tp,LOCATION_MZONE,0,nil)
	if not kiCard and not lilCard then return end
	local choseKi=(kiCard~=nil)
	local choseLil=(lilCard~=nil)
	if choseKi and choseLil then
		local opt=Duel.SelectOption(tp,aux.Stringid(id,0),aux.Stringid(id,3),aux.Stringid(id,4))
		if opt==0 then choseLil=false
		elseif opt==1 then choseKi=false end
	end
	local die=Duel.TossDice(tp,1)
	local coin=Duel.TossCoin(tp,1)
	local satisfied=(coin==1 and die>=3) or (coin==0 and die>=5)
	local drained=(coin==1 and die>=5)
	if satisfied then
		Era.GrantLiveWinPass(tp,choseKi,choseLil)
	end
	if drained then
		Duel.Damage(tp,1000,REASON_EFFECT)
	end
	-- EraLiveWin_Events.json: tg holds 1 or 2 selected twins (fanned out per target via EraDuelEvents sharedGroupOpening);
	-- die (1-6) arrives as duelCounters to drive dice reaction and Overtime vs Free Pass aftermath.
	local tg=Group.CreateGroup()
	if choseKi and kiCard then tg:AddCard(kiCard) end
	if choseLil and lilCard then tg:AddCard(lilCard) end
	local trig=(coin==1) and "bonus_heads" or "bonus_tails"
	Era.Trigger(e:GetHandler(),trig,tg,die)
end
